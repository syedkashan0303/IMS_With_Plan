using IMS.Core.Constants;
using IMS.Core.Domain.Inventory;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Inventory;

/// <summary>One item line entered on a new transfer.</summary>
public sealed record TransferLineInput(int ItemId, decimal QtyBase);

public sealed record TransferCreateResult(int Id, string TransferNo);

public sealed record TransferLineRow(
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal QtyBase,
    decimal UnitCost);

public sealed record TransferDetails(
    int Id,
    string TransferNo,
    DateTime Date,
    int FromWarehouseId,
    string FromWarehouse,
    int ToWarehouseId,
    string ToWarehouse,
    StockDocumentStatus Status,
    decimal TotalQty,
    string? Remarks,
    IReadOnlyList<TransferLineRow> Lines);

public sealed record TransferListRow(
    int Id,
    string TransferNo,
    DateTime Date,
    string FromWarehouse,
    string ToWarehouse,
    string Status,
    int ItemCount,
    decimal TotalQty,
    string? Remarks);

/// <summary>Item that currently has stock in the source warehouse (transfer entry sheet).</summary>
public sealed record TransferEntryRow(
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal QtyOnHand,
    decimal AvgCost);

public sealed class TransferSearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IStockTransferService
{
    /// <summary>
    /// Creates and immediately posts a transfer (no draft step): stock leaves the source warehouse and
    /// arrives in the destination warehouse in the same transaction. Throws when the source does not
    /// hold enough stock.
    /// </summary>
    Task<TransferCreateResult> CreateAsync(
        int fromWarehouseId,
        int toWarehouseId,
        string? remarks,
        IReadOnlyList<TransferLineInput> lines,
        CancellationToken cancellationToken = default);

    /// <summary>Rows for the transfer entry sheet: items with stock in the source warehouse.</summary>
    Task<IReadOnlyList<TransferEntryRow>> GetEntryAsync(
        int fromWarehouseId,
        CancellationToken cancellationToken = default);

    Task<string> PostAsync(int id, CancellationToken cancellationToken = default);

    Task<TransferDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<TransferListRow>> SearchAsync(
        TransferSearchQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Stock transfers (plan §8.3). A transfer created from the Stock on Hand screen posts immediately:
/// posting writes TransferOut and TransferIn for each line in one transaction, both at the source
/// warehouse's weighted average cost. <see cref="PostAsync"/> remains for older draft transfers.
/// </summary>
public class StockTransferService : IStockTransferService
{
    private const int MaxLines = 1000;

    private readonly AppDbContext _dbContext;
    private readonly IStockService _stockService;
    private readonly IDocumentSequenceService _documentSequence;

    public StockTransferService(
        AppDbContext dbContext,
        IStockService stockService,
        IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _stockService = stockService;
        _documentSequence = documentSequence;
    }

    public async Task<TransferCreateResult> CreateAsync(
        int fromWarehouseId,
        int toWarehouseId,
        string? remarks,
        IReadOnlyList<TransferLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        if (fromWarehouseId == toWarehouseId)
        {
            throw new BusinessException("The source and destination warehouses must be different.");
        }

        var warehouses = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == fromWarehouseId || w.Id == toWarehouseId)
            .Select(w => w.Id)
            .ToListAsync(cancellationToken);

        if (!warehouses.Contains(fromWarehouseId) || !warehouses.Contains(toWarehouseId))
        {
            throw new BusinessException("Select a valid source and destination warehouse.");
        }

        if (lines.Count == 0)
        {
            throw new BusinessException("Add at least one item to the transfer.");
        }

        if (lines.Count > MaxLines)
        {
            throw new BusinessException($"A maximum of {MaxLines} transfer lines can be saved at once.");
        }

        foreach (var line in lines)
        {
            if (line.QtyBase <= 0)
            {
                throw new BusinessException("Transfer quantity must be greater than zero.");
            }

            EntryLimits.Qty(line.QtyBase, "Transfer quantity");
        }

        var duplicate = lines
            .GroupBy(l => l.ItemId)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            throw new BusinessException("Each item can appear only once on a transfer.");
        }

        var itemIds = lines.Select(l => l.ItemId).ToArray();

        var items = await _dbContext.Items
            .Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        if (items.Count != itemIds.Length)
        {
            throw new BusinessException("One or more items were not found. Reload the page and try again.");
        }

        if (items.Values.Any(i => !i.IsActive))
        {
            throw new BusinessException("An inactive item cannot be transferred.");
        }

        var sourceBalances = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.WarehouseId == fromWarehouseId && itemIds.Contains(b.ItemId))
            .ToDictionaryAsync(b => b.ItemId, b => b.QtyOnHand, cancellationToken);

        foreach (var line in lines)
        {
            sourceBalances.TryGetValue(line.ItemId, out var onHand);

            if (line.QtyBase > onHand)
            {
                var code = items.TryGetValue(line.ItemId, out var item) ? item.Code : line.ItemId.ToString();

                throw new BusinessException(
                    $"Cannot move {line.QtyBase:0.####} of item {code}; only {onHand:0.####} is on hand " +
                    "in the source warehouse.");
            }
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var transferNo = await _documentSequence.NextAsync(
                DocumentTypes.Transfer,
                DocumentTypes.Transfer,
                DateTime.Today,
                cancellationToken);

            var transfer = new StockTransfer
            {
                TransferNo = transferNo,
                Date = DateTime.Today,
                FromWarehouseId = fromWarehouseId,
                ToWarehouseId = toWarehouseId,
                Status = StockDocumentStatus.Draft,
                TotalQty = lines.Sum(l => l.QtyBase),
                Remarks = Trim(remarks, 500)
            };

            _dbContext.StockTransfers.Add(transfer);

            foreach (var line in lines)
            {
                transfer.Lines.Add(new StockTransferLine
                {
                    ItemId = line.ItemId,
                    QtyBase = line.QtyBase
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            // Post immediately: the simplified Stock on Hand screen has no separate draft step.
            foreach (var line in transfer.Lines)
            {
                var sourceCost = await _dbContext.StockBalances
                    .AsNoTracking()
                    .Where(b => b.ItemId == line.ItemId && b.WarehouseId == fromWarehouseId)
                    .Select(b => (decimal?)b.AvgCost)
                    .FirstOrDefaultAsync(cancellationToken);

                var cost = sourceCost ?? 0m;

                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = fromWarehouseId,
                        Type = MovementType.TransferOut,
                        QtyBase = -line.QtyBase,
                        Date = transfer.Date,
                        ReferenceType = "Transfer",
                        ReferenceId = transfer.Id,
                        ReferenceNo = transfer.TransferNo,
                        Remarks = transfer.Remarks
                    },
                    cancellationToken);

                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = toWarehouseId,
                        Type = MovementType.TransferIn,
                        QtyBase = line.QtyBase,
                        UnitCost = cost,
                        Date = transfer.Date,
                        ReferenceType = "Transfer",
                        ReferenceId = transfer.Id,
                        ReferenceNo = transfer.TransferNo,
                        Remarks = transfer.Remarks
                    },
                    cancellationToken);

                line.UnitCost = cost;
            }

            transfer.Status = StockDocumentStatus.Posted;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new TransferCreateResult(transfer.Id, transferNo);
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
                "The transfer number was taken by another user. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<TransferEntryRow>> GetEntryAsync(
        int fromWarehouseId,
        CancellationToken cancellationToken = default)
    {
        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == fromWarehouseId, cancellationToken))
        {
            throw new BusinessException("The source warehouse was not found.");
        }

        return await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.WarehouseId == fromWarehouseId && b.QtyOnHand > 0)
            .Join(_dbContext.Items, b => b.ItemId, i => i.Id, (b, i) => new { b, i })
            .OrderBy(x => x.i.Code)
            .Select(x => new TransferEntryRow(
                x.i.Id,
                x.i.Code,
                x.i.Name,
                x.i.BaseUom != null ? x.i.BaseUom.Name : string.Empty,
                x.b.QtyOnHand,
                x.b.AvgCost))
            .ToListAsync(cancellationToken);
    }

    public async Task<string> PostAsync(int id, CancellationToken cancellationToken = default)
    {
        var transfer = await _dbContext.StockTransfers
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (transfer is null)
        {
            throw new BusinessException("The transfer was not found.");
        }

        if (transfer.Status != StockDocumentStatus.Draft)
        {
            throw new BusinessException("This transfer has already been posted.");
        }

        var lines = await _dbContext.StockTransferLines
            .Where(l => l.TransferId == id)
            .OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);

        if (lines.Count == 0)
        {
            throw new BusinessException("The transfer has no lines.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            foreach (var line in lines)
            {
                var sourceCost = await _dbContext.StockBalances
                    .AsNoTracking()
                    .Where(b => b.ItemId == line.ItemId && b.WarehouseId == transfer.FromWarehouseId)
                    .Select(b => (decimal?)b.AvgCost)
                    .FirstOrDefaultAsync(cancellationToken);

                var cost = sourceCost ?? 0m;

                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = transfer.FromWarehouseId,
                        Type = MovementType.TransferOut,
                        QtyBase = -line.QtyBase,
                        Date = transfer.Date,
                        ReferenceType = "Transfer",
                        ReferenceId = transfer.Id,
                        ReferenceNo = transfer.TransferNo,
                        Remarks = transfer.Remarks
                    },
                    cancellationToken);

                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = transfer.ToWarehouseId,
                        Type = MovementType.TransferIn,
                        QtyBase = line.QtyBase,
                        UnitCost = cost,
                        Date = transfer.Date,
                        ReferenceType = "Transfer",
                        ReferenceId = transfer.Id,
                        ReferenceNo = transfer.TransferNo,
                        Remarks = transfer.Remarks
                    },
                    cancellationToken);

                line.UnitCost = cost;
            }

            transfer.Status = StockDocumentStatus.Posted;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return transfer.TransferNo;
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
                "This transfer was posted by another user at the same time. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<TransferDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var transfer = await _dbContext.StockTransfers
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (transfer is null)
        {
            return null;
        }

        var warehouseIds = new[] { transfer.FromWarehouseId, transfer.ToWarehouseId };
        var warehouses = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);

        var lines = await _dbContext.StockTransferLines
            .AsNoTracking()
            .Where(l => l.TransferId == id)
            .OrderBy(l => l.Id)
            .Select(l => new { l.ItemId, l.QtyBase, l.UnitCost })
            .ToListAsync(cancellationToken);

        var itemIds = lines.Select(l => l.ItemId).Distinct().ToArray();

        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        return new TransferDetails(
            transfer.Id,
            transfer.TransferNo,
            transfer.Date,
            transfer.FromWarehouseId,
            warehouses.GetValueOrDefault(transfer.FromWarehouseId, string.Empty),
            transfer.ToWarehouseId,
            warehouses.GetValueOrDefault(transfer.ToWarehouseId, string.Empty),
            transfer.Status,
            transfer.TotalQty,
            transfer.Remarks,
            lines
                .Select(l =>
                {
                    items.TryGetValue(l.ItemId, out var item);

                    return new TransferLineRow(
                        l.ItemId,
                        item?.Code ?? string.Empty,
                        item?.Name ?? string.Empty,
                        item?.BaseUom ?? string.Empty,
                        l.QtyBase,
                        l.UnitCost);
                })
                .ToList());
    }

    public async Task<IPagedList<TransferListRow>> SearchAsync(
        TransferSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var transfers = _dbContext.StockTransfers
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            transfers = transfers.Where(t =>
                t.TransferNo.Contains(search) || (t.Remarks != null && t.Remarks.Contains(search)));
        }

        if (Enum.TryParse<StockDocumentStatus>(query.Status, ignoreCase: true, out var status))
        {
            transfers = transfers.Where(t => t.Status == status);
        }

        transfers = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("transferno", "asc") => transfers.OrderBy(t => t.TransferNo),
            ("transferno", _) => transfers.OrderByDescending(t => t.TransferNo),
            ("status", "asc") => transfers.OrderBy(t => t.Status).ThenBy(t => t.Date),
            ("status", _) => transfers.OrderByDescending(t => t.Status).ThenByDescending(t => t.Date),
            ("date", "asc") => transfers.OrderBy(t => t.Date).ThenBy(t => t.Id),
            _ => transfers.OrderByDescending(t => t.Date).ThenByDescending(t => t.Id)
        };

        var page = await transfers
            .Select(t => new
            {
                t.Id,
                t.TransferNo,
                t.Date,
                t.FromWarehouseId,
                t.ToWarehouseId,
                t.Status,
                t.TotalQty,
                t.Remarks,
                ItemCount = _dbContext.StockTransferLines.Count(l => l.TransferId == t.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var warehouseIds = page
            .SelectMany(t => new[] { t.FromWarehouseId, t.ToWarehouseId })
            .Distinct()
            .ToArray();

        var warehouseNames = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);

        var rows = page
            .Select(t => new TransferListRow(
                t.Id,
                t.TransferNo,
                t.Date,
                warehouseNames.GetValueOrDefault(t.FromWarehouseId, string.Empty),
                warehouseNames.GetValueOrDefault(t.ToWarehouseId, string.Empty),
                t.Status.DisplayName(),
                t.ItemCount,
                t.TotalQty,
                t.Remarks))
            .ToList();

        return PagedList<TransferListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
