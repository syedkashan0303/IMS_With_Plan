using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Inventory;

/// <summary>One opening stock line entered on the screen.</summary>
public sealed record OpeningStockLineInput(int ItemId, decimal QtyBase, decimal UnitCost);

/// <summary>Row of the opening stock grid for one item in the selected warehouse.</summary>
public sealed record OpeningStockRow(
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal QtyOnHand,
    decimal AvgCost,
    bool IsPosted);

/// <summary>Opening stock screen data for one warehouse.</summary>
public sealed record OpeningStockEntry(
    int WarehouseId,
    string WarehouseName,
    IReadOnlyList<OpeningStockRow> Rows);

public interface IOpeningStockService
{
    Task<OpeningStockEntry> GetEntryAsync(int warehouseId, CancellationToken cancellationToken = default);

    /// <summary>Posts the entered quantities as opening stock movements and returns the line count.</summary>
    Task<int> PostAsync(
        int warehouseId,
        IReadOnlyList<OpeningStockLineInput> lines,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Opening stock (plan §8.3): a one-time count per item and warehouse. Once an item has an
/// <see cref="MovementType.OpeningStock"/> movement in a warehouse it cannot be posted again there;
/// later corrections must use a stock adjustment (D6).
/// </summary>
public class OpeningStockService : IOpeningStockService
{
    private const int MaxLines = 1000;

    private readonly AppDbContext _dbContext;
    private readonly IStockService _stockService;

    public OpeningStockService(AppDbContext dbContext, IStockService stockService)
    {
        _dbContext = dbContext;
        _stockService = stockService;
    }

    public async Task<OpeningStockEntry> GetEntryAsync(int warehouseId, CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == warehouseId, cancellationToken);

        if (warehouse is null)
        {
            throw new BusinessException("The warehouse was not found.");
        }

        var balances = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.WarehouseId == warehouseId)
            .ToDictionaryAsync(b => b.ItemId, cancellationToken);

        var postedItemIds = await _dbContext.StockMovements
            .AsNoTracking()
            .Where(m => m.WarehouseId == warehouseId && m.MovementType == MovementType.OpeningStock)
            .Select(m => m.ItemId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var posted = postedItemIds.ToHashSet();

        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive)
            .OrderBy(i => i.Code)
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .ToListAsync(cancellationToken);

        var rows = items
            .Select(i =>
            {
                balances.TryGetValue(i.Id, out var balance);

                return new OpeningStockRow(
                    i.Id,
                    i.Code,
                    i.Name,
                    i.BaseUom,
                    balance?.QtyOnHand ?? 0m,
                    balance?.AvgCost ?? 0m,
                    posted.Contains(i.Id));
            })
            .ToList();

        return new OpeningStockEntry(warehouse.Id, warehouse.Name, rows);
    }

    public async Task<int> PostAsync(
        int warehouseId,
        IReadOnlyList<OpeningStockLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == warehouseId, cancellationToken))
        {
            throw new BusinessException("The warehouse was not found.");
        }

        if (lines.Count > MaxLines)
        {
            throw new BusinessException($"A maximum of {MaxLines} opening stock lines can be posted at once.");
        }

        foreach (var line in lines)
        {
            if (line.QtyBase < 0)
            {
                throw new BusinessException("Opening quantity cannot be negative. Use a stock adjustment to reduce stock.");
            }

            if (line.UnitCost < 0)
            {
                throw new BusinessException("Unit cost cannot be negative.");
            }
        }

        var entries = lines.Where(l => l.QtyBase > 0).ToList();

        if (entries.Count == 0)
        {
            throw new BusinessException("Enter an opening quantity for at least one item.");
        }

        var duplicate = entries
            .GroupBy(l => l.ItemId)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            throw new BusinessException("Each item can appear only once in the opening stock entry.");
        }

        var itemIds = entries.Select(l => l.ItemId).ToArray();

        var items = await _dbContext.Items
            .Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        if (items.Count != itemIds.Length)
        {
            throw new BusinessException("One or more items were not found. Reload the page and try again.");
        }

        if (items.Values.Any(i => !i.IsActive))
        {
            throw new BusinessException("Opening stock cannot be posted for an inactive item.");
        }

        var alreadyPosted = await _dbContext.StockMovements
            .Where(m => m.WarehouseId == warehouseId
                        && m.MovementType == MovementType.OpeningStock
                        && itemIds.Contains(m.ItemId))
            .Select(m => m.ItemId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (alreadyPosted.Count > 0)
        {
            var codes = alreadyPosted
                .Select(id => items.TryGetValue(id, out var item) ? item.Code : id.ToString())
                .OrderBy(code => code);

            throw new BusinessException(
                $"Opening stock was already posted for: {string.Join(", ", codes)}. Use a stock adjustment instead.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            foreach (var entry in entries)
            {
                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = entry.ItemId,
                        WarehouseId = warehouseId,
                        Type = MovementType.OpeningStock,
                        QtyBase = entry.QtyBase,
                        UnitCost = entry.UnitCost,
                        Date = DateTime.Today,
                        ReferenceType = "OpeningStock",
                        ReferenceNo = string.Empty,
                        Remarks = "Opening stock entry"
                    },
                    cancellationToken);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Another user changed this stock at the same time. Reload the page and try again.");
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "This stock was changed by another user at the same time. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        return entries.Count;
    }
}
