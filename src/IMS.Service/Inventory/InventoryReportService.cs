using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Inventory;

public sealed class StockOnHandQuery
{
    public string? Search { get; set; }

    public int? CategoryId { get; set; }

    public int? WarehouseId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed record StockOnHandRow(
    int ItemId,
    string Code,
    string Name,
    string Category,
    string Warehouse,
    string BaseUom,
    decimal QtyOnHand,
    decimal AvgCost,
    decimal Value);

public sealed record StockOnHandSummary(int ItemCount, decimal TotalQty, decimal TotalValue);

public sealed class StockLedgerQuery
{
    public int ItemId { get; set; }

    public int WarehouseId { get; set; }

    public DateTime From { get; set; } = DateTime.Today.AddMonths(-1);

    public DateTime To { get; set; } = DateTime.Today;

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 25;
}

/// <summary>Unmapped row of the running-balance ledger query.</summary>
public sealed class StockLedgerRow
{
    public long Id { get; set; }

    public DateTime Date { get; set; }

    public string MovementType { get; set; } = string.Empty;

    public string ReferenceType { get; set; } = string.Empty;

    public string ReferenceNo { get; set; } = string.Empty;

    public decimal QtyBase { get; set; }

    public decimal UnitCost { get; set; }

    public decimal RunningBalance { get; set; }

    public string? Remarks { get; set; }
}

public sealed record StockLedgerPage(
    IReadOnlyList<StockLedgerRow> Rows,
    int TotalCount,
    decimal OpeningBalance,
    decimal ClosingBalance,
    int PageIndex,
    int PageSize);

public sealed class LowStockQuery
{
    public string? Search { get; set; }

    public int? CategoryId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed record LowStockRow(
    int ItemId,
    string Code,
    string Name,
    string Category,
    string BaseUom,
    decimal QtyOnHand,
    decimal ReorderLevel,
    decimal ReorderQty);

public sealed record InventoryItemOption(int Id, string Code, string Name, string BaseUom);

public interface IInventoryReportService
{
    Task<IPagedList<StockOnHandRow>> GetStockOnHandAsync(
        StockOnHandQuery query,
        bool includeCost,
        CancellationToken cancellationToken = default);

    Task<StockOnHandSummary> GetStockOnHandSummaryAsync(
        StockOnHandQuery query,
        bool includeCost,
        CancellationToken cancellationToken = default);

    Task<StockLedgerPage> GetLedgerAsync(
        StockLedgerQuery query,
        CancellationToken cancellationToken = default);

    Task<IPagedList<LowStockRow>> GetLowStockAsync(
        LowStockQuery query,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LowStockRow>> GetLowStockItemsAsync(
        int take,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InventoryItemOption>> GetItemOptionsAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only inventory reports (plan §9): stock on hand, stock ledger with a running balance and
/// low stock across warehouses.
/// </summary>
public class InventoryReportService : IInventoryReportService
{
    private readonly AppDbContext _dbContext;

    public InventoryReportService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IPagedList<StockOnHandRow>> GetStockOnHandAsync(
        StockOnHandQuery query,
        bool includeCost,
        CancellationToken cancellationToken = default)
    {
        var rows = ApplyStockOnHandSort(BuildStockOnHandQuery(query, includeCost), query);

        return await rows.ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);
    }

    public async Task<StockOnHandSummary> GetStockOnHandSummaryAsync(
        StockOnHandQuery query,
        bool includeCost,
        CancellationToken cancellationToken = default)
    {
        var rows = BuildStockOnHandQuery(query, includeCost);

        var summary = await rows
            .GroupBy(_ => 1)
            .Select(g => new StockOnHandSummary(
                g.Select(r => r.ItemId).Distinct().Count(),
                g.Sum(r => r.QtyOnHand),
                g.Sum(r => r.Value)))
            .FirstOrDefaultAsync(cancellationToken);

        return summary ?? new StockOnHandSummary(0, 0m, 0m);
    }

    public async Task<StockLedgerPage> GetLedgerAsync(
        StockLedgerQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.ItemId <= 0 || query.WarehouseId <= 0)
        {
            throw new BusinessException("Select an item and a warehouse to view the ledger.");
        }

        var from = query.From.Date;
        var to = query.To.Date;

        if (to < from)
        {
            throw new BusinessException("The from date cannot be after the to date.");
        }

        var pageIndex = Math.Max(1, query.PageIndex);
        var pageSize = Math.Clamp(query.PageSize, 1, 500);
        var offset = (pageIndex - 1) * pageSize;

        // The column is a date. Binding a plain DateTime would be sent as timestamptz, which Npgsql
        // rejects unless the value is UTC; date-only parameters also keep the range time-zone free.
        var fromDate = DateOnly.FromDateTime(from);
        var toDate = DateOnly.FromDateTime(to);

        var movements = _dbContext.StockMovements
            .AsNoTracking()
            .Where(m => m.ItemId == query.ItemId
                        && m.WarehouseId == query.WarehouseId
                        && m.MovementDate >= from
                        && m.MovementDate <= to);

        var totalCount = await movements.CountAsync(cancellationToken);

        var openingBalance = await _dbContext.StockMovements
            .AsNoTracking()
            .Where(m => m.ItemId == query.ItemId
                        && m.WarehouseId == query.WarehouseId
                        && m.MovementDate < from)
            .SumAsync(m => (decimal?)m.QtyBase, cancellationToken) ?? 0m;

        var rangeSum = await movements.SumAsync(m => (decimal?)m.QtyBase, cancellationToken) ?? 0m;

        // The running balance must be calculated over the whole date range before paging, so the page
        // is taken from a windowed query instead of paging the rows first (plan §12). It starts from the
        // balance before the range, so the last row equals the closing balance.
        var rows = await _dbContext.Database
            .SqlQuery<StockLedgerRow>(
                $"""
                 WITH filtered AS (
                     SELECT m."Id" AS "Id",
                            m."MovementDate" AS "Date",
                            m."MovementType" AS "MovementType",
                            m."ReferenceType" AS "ReferenceType",
                            m."ReferenceNo" AS "ReferenceNo",
                            m."QtyBase" AS "QtyBase",
                            m."UnitCost" AS "UnitCost",
                            m."Remarks" AS "Remarks",
                            {openingBalance} + SUM(m."QtyBase")
                                OVER (ORDER BY m."MovementDate", m."Id") AS "RunningBalance"
                     FROM "StockMovements" m
                     WHERE m."ItemId" = {query.ItemId}
                       AND m."WarehouseId" = {query.WarehouseId}
                       AND m."MovementDate" >= {fromDate}
                       AND m."MovementDate" <= {toDate}
                 )
                 SELECT "Id", "Date", "MovementType", "ReferenceType", "ReferenceNo",
                        "QtyBase", "UnitCost", "RunningBalance", "Remarks"
                 FROM filtered
                 ORDER BY "Date", "Id"
                 LIMIT {pageSize} OFFSET {offset}
                 """)
            .ToListAsync(cancellationToken);

        return new StockLedgerPage(
            rows,
            totalCount,
            openingBalance,
            openingBalance + rangeSum,
            pageIndex,
            pageSize);
    }

    public async Task<IPagedList<LowStockRow>> GetLowStockAsync(
        LowStockQuery query,
        CancellationToken cancellationToken = default)
    {
        var rows = BuildLowStockQuery(query);

        rows = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => rows.OrderByDescending(r => r.Name).ThenBy(r => r.Code),
            ("name", _) => rows.OrderBy(r => r.Name).ThenBy(r => r.Code),
            ("qty", "desc") => rows.OrderByDescending(r => r.QtyOnHand).ThenBy(r => r.Code),
            ("qty", _) => rows.OrderBy(r => r.QtyOnHand).ThenBy(r => r.Code),
            ("reorderlevel", "desc") => rows.OrderByDescending(r => r.ReorderLevel).ThenBy(r => r.Code),
            ("reorderlevel", _) => rows.OrderBy(r => r.ReorderLevel).ThenBy(r => r.Code),
            ("code", "desc") => rows.OrderByDescending(r => r.Code),
            _ => rows.OrderBy(r => r.Code)
        };

        return await rows.ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);
    }

    public async Task<IReadOnlyList<LowStockRow>> GetLowStockItemsAsync(
        int take,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 100);

        return await BuildLowStockQuery(new LowStockQuery())
            .OrderBy(r => r.QtyOnHand)
            .ThenBy(r => r.Code)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryItemOption>> GetItemOptionsAsync(
        CancellationToken cancellationToken = default) =>
        await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive)
            .OrderBy(i => i.Code)
            .Select(i => new InventoryItemOption(
                i.Id,
                i.Code,
                i.Name,
                i.BaseUom != null ? i.BaseUom.Name : string.Empty))
            .ToListAsync(cancellationToken);

    private IQueryable<StockOnHandRow> BuildStockOnHandQuery(StockOnHandQuery query, bool includeCost)
    {
        var balances = from b in _dbContext.StockBalances.AsNoTracking()
                       join i in _dbContext.Items on b.ItemId equals i.Id
                       join w in _dbContext.Warehouses on b.WarehouseId equals w.Id
                       select new { b, i, w };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            balances = balances.Where(x => x.i.Code.Contains(search) || x.i.Name.Contains(search));
        }

        if (query.CategoryId.HasValue)
        {
            balances = balances.Where(x => x.i.CategoryId == query.CategoryId.Value);
        }

        if (query.WarehouseId.HasValue)
        {
            balances = balances.Where(x => x.b.WarehouseId == query.WarehouseId.Value);
        }

        return balances.Select(x => new StockOnHandRow(
            x.i.Id,
            x.i.Code,
            x.i.Name,
            x.i.Category != null ? x.i.Category.Name : string.Empty,
            x.w.Name,
            x.i.BaseUom != null ? x.i.BaseUom.Name : string.Empty,
            x.b.QtyOnHand,
            includeCost ? x.b.AvgCost : 0m,
            includeCost ? x.b.QtyOnHand * x.b.AvgCost : 0m));
    }

    private IQueryable<LowStockRow> BuildLowStockQuery(LowStockQuery query)
    {
        var totals = _dbContext.StockBalances
            .AsNoTracking()
            .GroupBy(b => b.ItemId)
            .Select(g => new { ItemId = g.Key, Qty = g.Sum(b => b.QtyOnHand) });

        var items = from i in _dbContext.Items.AsNoTracking()
                    join u in _dbContext.UnitsOfMeasure on i.BaseUomId equals u.Id
                    join t in totals on i.Id equals t.ItemId into totalsForItem
                    from t in totalsForItem.DefaultIfEmpty()
                    where i.IsActive && i.ReorderLevel > 0
                    select new
                    {
                        i,
                        u,
                        Qty = t == null ? 0m : t.Qty
                    };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            items = items.Where(x => x.i.Code.Contains(search) || x.i.Name.Contains(search));
        }

        if (query.CategoryId.HasValue)
        {
            items = items.Where(x => x.i.CategoryId == query.CategoryId.Value);
        }

        return items
            .Where(x => x.Qty <= x.i.ReorderLevel)
            .Select(x => new LowStockRow(
                x.i.Id,
                x.i.Code,
                x.i.Name,
                x.i.Category != null ? x.i.Category.Name : string.Empty,
                x.u.Name,
                x.Qty,
                x.i.ReorderLevel,
                x.i.ReorderQty));
    }

    private static IQueryable<StockOnHandRow> ApplyStockOnHandSort(
        IQueryable<StockOnHandRow> rows,
        StockOnHandQuery query) =>
        (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("name", "desc") => rows.OrderByDescending(r => r.Name).ThenBy(r => r.Code),
            ("name", _) => rows.OrderBy(r => r.Name).ThenBy(r => r.Code),
            ("category", "desc") => rows.OrderByDescending(r => r.Category).ThenBy(r => r.Code),
            ("category", _) => rows.OrderBy(r => r.Category).ThenBy(r => r.Code),
            ("warehouse", "desc") => rows.OrderByDescending(r => r.Warehouse).ThenBy(r => r.Code),
            ("warehouse", _) => rows.OrderBy(r => r.Warehouse).ThenBy(r => r.Code),
            ("qty", "desc") => rows.OrderByDescending(r => r.QtyOnHand).ThenBy(r => r.Code),
            ("qty", _) => rows.OrderBy(r => r.QtyOnHand).ThenBy(r => r.Code),
            ("avgcost", "desc") => rows.OrderByDescending(r => r.AvgCost).ThenBy(r => r.Code),
            ("avgcost", _) => rows.OrderBy(r => r.AvgCost).ThenBy(r => r.Code),
            ("value", "desc") => rows.OrderByDescending(r => r.Value).ThenBy(r => r.Code),
            ("value", _) => rows.OrderBy(r => r.Value).ThenBy(r => r.Code),
            ("code", "desc") => rows.OrderByDescending(r => r.Code).ThenBy(r => r.Warehouse),
            _ => rows.OrderBy(r => r.Code).ThenBy(r => r.Warehouse)
        };
}
