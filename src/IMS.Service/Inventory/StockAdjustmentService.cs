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

/// <summary>
/// One item entered on the adjustment sheet. <paramref name="Qty"/> is the quantity to add when the
/// reason is <see cref="StockAdjustmentReason.Opening"/>, or to write off for every other reason.
/// <paramref name="UnitCost"/> is used only for stock that is added.
/// </summary>
public sealed record AdjustmentLineInput(int ItemId, decimal Qty, decimal UnitCost = 0m);

/// <summary>Row of the count sheet for one active item.</summary>
public sealed record AdjustmentEntryRow(
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal SystemQty,
    decimal AvgCost);

/// <summary>Count sheet data for one warehouse.</summary>
public sealed record AdjustmentEntry(
    int WarehouseId,
    string WarehouseName,
    IReadOnlyList<AdjustmentEntryRow> Rows);

/// <summary>Result of a posted adjustment.</summary>
public sealed record AdjustmentPostResult(int Id, string AdjustmentNo, int LineCount, decimal TotalValue);

/// <summary>One row of the adjustment history grid.</summary>
public sealed record AdjustmentHistoryRow(
    int Id,
    string AdjustmentNo,
    DateTime Date,
    string Warehouse,
    string Reason,
    decimal? TotalValue,
    int LineCount,
    string? Remarks);

public sealed record AdjustmentDetailsRow(
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal SystemQty,
    decimal CountedQty,
    decimal DiffQty,
    decimal UnitCost,
    decimal Value);

public sealed record AdjustmentDetails(
    int Id,
    string AdjustmentNo,
    DateTime Date,
    string Warehouse,
    string Reason,
    string Status,
    decimal TotalValue,
    string? Remarks,
    IReadOnlyList<AdjustmentDetailsRow> Lines);

public sealed class AdjustmentSearchQuery
{
    public string? Search { get; set; }

    public int? WarehouseId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IStockAdjustmentService
{
    Task<AdjustmentEntry> GetEntryAsync(int warehouseId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts an adjustment. <see cref="StockAdjustmentReason.Opening"/> adds stock (first entry or
    /// balance forward); every other reason writes stock off. The caller must pass
    /// <paramref name="allowAboveThreshold"/> when the current user holds <c>Inventory.AdjustApprove</c>;
    /// otherwise a write-off above the configured threshold is rejected (plan §8.3).
    /// </summary>
    Task<AdjustmentPostResult> PostAsync(
        int warehouseId,
        StockAdjustmentReason reason,
        string? remarks,
        IReadOnlyList<AdjustmentLineInput> lines,
        bool allowAboveThreshold,
        CancellationToken cancellationToken = default);

    Task<IPagedList<AdjustmentHistoryRow>> SearchAsync(
        AdjustmentSearchQuery query,
        bool showCost,
        CancellationToken cancellationToken = default);

    Task<AdjustmentDetails?> GetAsync(int id, CancellationToken cancellationToken = default);
}

public class StockAdjustmentService : IStockAdjustmentService
{
    private const int MaxLines = 1000;

    private readonly AppDbContext _dbContext;
    private readonly IStockService _stockService;
    private readonly ISettingService _settingService;
    private readonly IDocumentSequenceService _documentSequence;

    public StockAdjustmentService(
        AppDbContext dbContext,
        IStockService stockService,
        ISettingService settingService,
        IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _stockService = stockService;
        _settingService = settingService;
        _documentSequence = documentSequence;
    }

    public async Task<AdjustmentEntry> GetEntryAsync(int warehouseId, CancellationToken cancellationToken = default)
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

                return new AdjustmentEntryRow(
                    i.Id,
                    i.Code,
                    i.Name,
                    i.BaseUom,
                    balance?.QtyOnHand ?? 0m,
                    balance?.AvgCost ?? 0m);
            })
            .ToList();

        return new AdjustmentEntry(warehouse.Id, warehouse.Name, rows);
    }

    public async Task<AdjustmentPostResult> PostAsync(
        int warehouseId,
        StockAdjustmentReason reason,
        string? remarks,
        IReadOnlyList<AdjustmentLineInput> lines,
        bool allowAboveThreshold,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new BusinessException("Select a reason for the adjustment.");
        }

        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == warehouseId, cancellationToken))
        {
            throw new BusinessException("The warehouse was not found.");
        }

        if (lines.Count == 0)
        {
            throw new BusinessException("Enter a quantity for at least one item.");
        }

        if (lines.Count > MaxLines)
        {
            throw new BusinessException($"A maximum of {MaxLines} adjustment lines can be posted at once.");
        }

        foreach (var line in lines)
        {
            if (line.Qty <= 0)
            {
                throw new BusinessException("Adjustment quantity must be greater than zero.");
            }

            if (line.UnitCost < 0)
            {
                throw new BusinessException("Unit cost cannot be negative.");
            }

            EntryLimits.Qty(line.Qty, "Adjustment quantity");
            EntryLimits.UnitPrice(line.UnitCost, "Unit cost");
        }

        var duplicate = lines
            .GroupBy(l => l.ItemId)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            throw new BusinessException("Each item can appear only once on the adjustment sheet.");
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
            throw new BusinessException("An inactive item cannot be adjusted.");
        }

        var balances = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.WarehouseId == warehouseId && itemIds.Contains(b.ItemId))
            .ToDictionaryAsync(b => b.ItemId, cancellationToken);

        var isOpening = reason == StockAdjustmentReason.Opening;
        var entries = new List<AdjustmentComputation>();

        foreach (var line in lines)
        {
            balances.TryGetValue(line.ItemId, out var balance);

            var systemQty = balance?.QtyOnHand ?? 0m;

            if (!isOpening && line.Qty > systemQty)
            {
                var code = items.TryGetValue(line.ItemId, out var item) ? item.Code : line.ItemId.ToString();

                throw new BusinessException(
                    $"Cannot write off {line.Qty:0.####} of item {code}; only {systemQty:0.####} is on hand.");
            }

            // Opening adds stock, every other reason writes it off.
            var diff = isOpening ? line.Qty : -line.Qty;

            var unitCost = balance?.AvgCost ?? 0m;

            if (isOpening && line.UnitCost > 0)
            {
                unitCost = line.UnitCost;
            }

            entries.Add(new AdjustmentComputation(
                line.ItemId,
                systemQty,
                systemQty + diff,
                diff,
                unitCost,
                Math.Abs(diff) * unitCost));
        }

        var totalValue = entries.Sum(e => e.Value);

        var threshold = await _settingService.GetDecimalAsync(SettingNames.AdjustmentApprovalThreshold);

        // Opening stock is initial data entry, not a correction, so the write-off approval threshold
        // does not apply to it.
        if (!isOpening && !allowAboveThreshold && threshold > 0 && totalValue > threshold)
        {
            throw new BusinessException(
                "This adjustment is above the approval threshold. A manager with the adjustment approval " +
                "permission must post it.");
        }

        var reasonText = reason.DisplayName();
        var referenceRemarks = string.IsNullOrWhiteSpace(remarks) ? reasonText : $"{reasonText}: {remarks.Trim()}";

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var adjustmentNo = await _documentSequence.NextAsync(
                DocumentTypes.Adjustment,
                DocumentTypes.Adjustment,
                DateTime.Today,
                cancellationToken);

            var adjustment = new StockAdjustment
            {
                AdjustmentNo = adjustmentNo,
                Date = DateTime.Today,
                WarehouseId = warehouseId,
                Reason = reason,
                Status = StockDocumentStatus.Posted,
                TotalValue = totalValue,
                Remarks = Trim(remarks, 500)
            };

            _dbContext.StockAdjustments.Add(adjustment);

            foreach (var entry in entries)
            {
                adjustment.Lines.Add(new StockAdjustmentLine
                {
                    ItemId = entry.ItemId,
                    WarehouseId = warehouseId,
                    SystemQty = entry.SystemQty,
                    CountedQty = entry.CountedQty,
                    DiffQty = entry.DiffQty,
                    UnitCost = entry.UnitCost,
                    Value = entry.Value
                });
            }

            // The header id is needed for the ledger reference, so save the document first (still inside
            // the transaction; a failure rolls the document back too).
            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var entry in entries)
            {
                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = entry.ItemId,
                        WarehouseId = warehouseId,
                        Type = entry.DiffQty > 0 ? MovementType.AdjustmentIn : MovementType.AdjustmentOut,
                        QtyBase = entry.DiffQty,
                        UnitCost = entry.UnitCost,
                        Date = DateTime.Today,
                        ReferenceType = "Adjustment",
                        ReferenceId = adjustment.Id,
                        ReferenceNo = adjustmentNo,
                        Remarks = referenceRemarks
                    },
                    cancellationToken);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new AdjustmentPostResult(adjustment.Id, adjustmentNo, entries.Count, totalValue);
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
                "This adjustment was posted by another user at the same time. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IPagedList<AdjustmentHistoryRow>> SearchAsync(
        AdjustmentSearchQuery query,
        bool showCost,
        CancellationToken cancellationToken = default)
    {
        var adjustments = _dbContext.StockAdjustments
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            adjustments = adjustments.Where(a =>
                a.AdjustmentNo.Contains(search) || (a.Remarks != null && a.Remarks.Contains(search)));
        }

        if (query.WarehouseId.HasValue)
        {
            adjustments = adjustments.Where(a => a.WarehouseId == query.WarehouseId.Value);
        }

        adjustments = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("adjustmentno", "asc") => adjustments.OrderBy(a => a.AdjustmentNo),
            ("adjustmentno", _) => adjustments.OrderByDescending(a => a.AdjustmentNo),
            ("totalvalue", "asc") => adjustments.OrderBy(a => a.TotalValue).ThenBy(a => a.Id),
            ("totalvalue", _) => adjustments.OrderByDescending(a => a.TotalValue).ThenByDescending(a => a.Id),
            ("date", "asc") => adjustments.OrderBy(a => a.Date).ThenBy(a => a.Id),
            _ => adjustments.OrderByDescending(a => a.Date).ThenByDescending(a => a.Id)
        };

        var page = await adjustments
            .Select(a => new
            {
                a.Id,
                a.AdjustmentNo,
                a.Date,
                a.WarehouseId,
                a.Reason,
                a.TotalValue,
                a.Remarks,
                LineCount = _dbContext.StockAdjustmentLines.Count(l => l.AdjustmentId == a.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var warehouseIds = page.Select(a => a.WarehouseId).Distinct().ToArray();
        var warehouseNames = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);

        var rows = page
            .Select(a => new AdjustmentHistoryRow(
                a.Id,
                a.AdjustmentNo,
                a.Date,
                warehouseNames.TryGetValue(a.WarehouseId, out var name) ? name : string.Empty,
                a.Reason.DisplayName(),
                showCost ? a.TotalValue : null,
                a.LineCount,
                a.Remarks))
            .ToList();

        return PagedList<AdjustmentHistoryRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public async Task<AdjustmentDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.StockAdjustments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == header.WarehouseId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var lineData = await _dbContext.StockAdjustmentLines
            .AsNoTracking()
            .Where(l => l.AdjustmentId == id)
            .OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);

        var itemIds = lineData.Select(l => l.ItemId).Distinct().ToArray();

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

        var lines = lineData
            .Select(l =>
            {
                items.TryGetValue(l.ItemId, out var item);

                return new AdjustmentDetailsRow(
                    l.ItemId,
                    item?.Code ?? string.Empty,
                    item?.Name ?? string.Empty,
                    item?.BaseUom ?? string.Empty,
                    l.SystemQty,
                    l.CountedQty,
                    l.DiffQty,
                    l.UnitCost,
                    l.Value);
            })
            .ToList();

        return new AdjustmentDetails(
            header.Id,
            header.AdjustmentNo,
            header.Date,
            warehouse,
            header.Reason.DisplayName(),
            header.Status.DisplayName(),
            header.TotalValue,
            header.Remarks,
            lines);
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

    private sealed record AdjustmentComputation(
        int ItemId,
        decimal SystemQty,
        decimal CountedQty,
        decimal DiffQty,
        decimal UnitCost,
        decimal Value);
}
