using IMS.Core.Domain.Inventory;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Inventory;

/// <summary>
/// One stock ledger posting (plan §6.4). <see cref="QtyBase"/> is expressed in the item base unit;
/// positive values are stock in, negative values are stock out. <see cref="UnitCost"/> is required for
/// stock in and ignored for stock out (the current weighted average is used).
/// </summary>
public sealed class StockPostingRequest
{
    public int ItemId { get; init; }

    public int WarehouseId { get; init; }

    public MovementType Type { get; init; }

    public decimal QtyBase { get; init; }

    public decimal UnitCost { get; init; }

    public DateTime Date { get; init; } = DateTime.Today;

    public string ReferenceType { get; init; } = string.Empty;

    public int ReferenceId { get; init; }

    public string ReferenceNo { get; init; } = string.Empty;

    public string? Remarks { get; init; }
}

/// <summary>Current stock of one item in one warehouse.</summary>
public sealed record StockBalanceSnapshot(int ItemId, int WarehouseId, decimal QtyOnHand, decimal AvgCost);

public interface IStockService
{
    /// <summary>
    /// Validates and stages one ledger row plus the balance update. The caller owns the transaction and
    /// must call <c>SaveChangesAsync</c>; the returned value is the cost per base unit used by the movement.
    /// </summary>
    Task<decimal> PostAsync(StockPostingRequest request, CancellationToken cancellationToken = default);

    Task<StockBalanceSnapshot?> GetBalanceAsync(int itemId, int warehouseId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The only place where stock is allowed to change (plan §4 and §6). It keeps the append-only ledger
/// and the weighted average balance in step and blocks stock out below zero unless the setting allows it.
/// </summary>
public class StockService : IStockService
{
    private readonly AppDbContext _dbContext;
    private readonly ISettingService _settingService;

    public StockService(AppDbContext dbContext, ISettingService settingService)
    {
        _dbContext = dbContext;
        _settingService = settingService;
    }

    public async Task<decimal> PostAsync(StockPostingRequest request, CancellationToken cancellationToken = default)
    {
        if (request.QtyBase == 0)
        {
            throw new BusinessException("Quantity cannot be zero.");
        }

        if (request.QtyBase > 0 && request.UnitCost < 0)
        {
            throw new BusinessException("Unit cost cannot be negative.");
        }

        if (!await _dbContext.Items.AnyAsync(i => i.Id == request.ItemId, cancellationToken))
        {
            throw new BusinessException("The item was not found.");
        }

        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == request.WarehouseId, cancellationToken))
        {
            throw new BusinessException("The warehouse was not found.");
        }

        var allowNegative = request.QtyBase < 0 && await _settingService.AllowNegativeStockAsync();

        // A balance created earlier in this unit of work is not in the database yet, so the query cannot
        // see it. Fall back to the change tracker to keep multiple postings before SaveChanges consistent.
        var balance = await _dbContext.StockBalances
            .FirstOrDefaultAsync(
                b => b.ItemId == request.ItemId && b.WarehouseId == request.WarehouseId,
                cancellationToken)
            ?? _dbContext.StockBalances.Local.FirstOrDefault(
                b => b.ItemId == request.ItemId && b.WarehouseId == request.WarehouseId);

        if (balance is null)
        {
            if (request.QtyBase < 0 && !allowNegative)
            {
                throw InsufficientStock(0m, -request.QtyBase);
            }

            balance = new StockBalance
            {
                ItemId = request.ItemId,
                WarehouseId = request.WarehouseId
            };

            _dbContext.StockBalances.Add(balance);
        }

        decimal costUsed;

        if (request.QtyBase > 0)
        {
            // Plan §6.3: weighted average cost, resetting when the previous quantity was zero or negative.
            costUsed = request.UnitCost;
            var newQty = balance.QtyOnHand + request.QtyBase;

            balance.AvgCost = balance.QtyOnHand <= 0
                ? request.UnitCost
                : ((balance.QtyOnHand * balance.AvgCost) + (request.QtyBase * request.UnitCost)) / newQty;

            balance.QtyOnHand = newQty;
        }
        else
        {
            if (!allowNegative && balance.QtyOnHand + request.QtyBase < 0)
            {
                throw InsufficientStock(balance.QtyOnHand, -request.QtyBase);
            }

            // Plan §6.3: stock out uses the current average and does not change it.
            costUsed = balance.AvgCost;
            balance.QtyOnHand += request.QtyBase;
        }

        balance.Version++;

        _dbContext.StockMovements.Add(new StockMovement
        {
            MovementDate = request.Date.Date,
            ItemId = request.ItemId,
            WarehouseId = request.WarehouseId,
            MovementType = request.Type,
            QtyBase = request.QtyBase,
            UnitCost = costUsed,
            ReferenceType = request.ReferenceType,
            ReferenceId = request.ReferenceId,
            ReferenceNo = request.ReferenceNo,
            Remarks = request.Remarks
        });

        return costUsed;
    }

    public async Task<StockBalanceSnapshot?> GetBalanceAsync(
        int itemId,
        int warehouseId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.ItemId == itemId && b.WarehouseId == warehouseId)
            .Select(b => new StockBalanceSnapshot(b.ItemId, b.WarehouseId, b.QtyOnHand, b.AvgCost))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static BusinessException InsufficientStock(decimal onHand, decimal requested) =>
        new($"Stock is insufficient. On hand: {onHand:0.####}, requested: {requested:0.####}.");
}
