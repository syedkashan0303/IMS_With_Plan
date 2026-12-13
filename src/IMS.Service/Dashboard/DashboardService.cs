using System.Globalization;
using IMS.Core.Enums;
using IMS.Service.Data;
using IMS.Service.Inventory;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Dashboard;

public sealed record DashboardSalesSummary(
    decimal SalesToday,
    int InvoicesTodayCount,
    decimal SalesThisMonth,
    int InvoicesThisMonthCount,
    int PendingSalesOrdersCount);

public sealed record DashboardPurchaseSummary(
    decimal PurchasesToday,
    int GrnsTodayCount,
    decimal PurchasesThisMonth,
    int GrnsThisMonthCount,
    int PendingPurchaseOrdersCount);

public sealed record DashboardInventorySummary(
    int LowStockCount,
    int StockedItemsCount,
    bool CanViewCost,
    decimal? StockValue);

public sealed record DashboardFinanceSummary(
    decimal TotalReceivable,
    int OpenInvoicesCount,
    decimal TotalPayable,
    int OpenPayablesCount);

public sealed record DashboardMonthlyTradePoint(
    string Label,
    decimal Sales,
    decimal Purchases);

public sealed record DashboardTopItemRow(
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal QtySoldBase,
    decimal SalesAmount);

public sealed record DashboardTopCustomerRow(
    int CustomerId,
    string Code,
    string Name,
    int InvoiceCount,
    decimal TotalSales);

public sealed record DashboardCategoryStockRow(
    int? CategoryId,
    string Category,
    int ItemCount,
    decimal Value);

public sealed record DashboardProductionPoint(
    string Label,
    decimal GoodQty,
    decimal ScrapQty,
    decimal ScrapPercent,
    int CompletedOrders);

public sealed record DashboardProductionTrend(
    int ActiveOrdersCount,
    decimal TotalGoodQty,
    decimal TotalScrapQty,
    decimal OverallScrapPercent,
    IReadOnlyList<DashboardProductionPoint> Points);

public interface IDashboardService
{
    Task<DashboardSalesSummary> GetSalesSummaryAsync(
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default);

    Task<DashboardPurchaseSummary> GetPurchaseSummaryAsync(
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default);

    Task<DashboardInventorySummary> GetInventorySummaryAsync(
        bool includeCost,
        CancellationToken cancellationToken = default);

    Task<DashboardFinanceSummary> GetFinanceSummaryAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DashboardMonthlyTradePoint>> GetSalesVsPurchaseTrendAsync(
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DashboardTopItemRow>> GetTopSellingItemsAsync(
        int take = 10,
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DashboardTopCustomerRow>> GetTopCustomersAsync(
        int take = 5,
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DashboardCategoryStockRow>> GetStockValueByCategoryAsync(
        CancellationToken cancellationToken = default);

    Task<DashboardProductionTrend> GetProductionTrendAsync(
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LowStockRow>> GetLowStockItemsAsync(
        int take = 10,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only dashboard queries (plan §9.1). Every method is completely independent, uses
/// <c>AsNoTracking()</c> server-side projections, and forwards <see cref="CancellationToken"/>
/// so each widget API endpoint runs in isolation without blocking other endpoints or pages.
/// </summary>
public class DashboardService : IDashboardService
{
    private readonly AppDbContext _dbContext;
    private readonly IInventoryReportService _inventoryReportService;

    public DashboardService(
        AppDbContext dbContext,
        IInventoryReportService inventoryReportService)
    {
        _dbContext = dbContext;
        _inventoryReportService = inventoryReportService;
    }

    public async Task<DashboardSalesSummary> GetSalesSummaryAsync(
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        var today = NormalizeDate(asOfDate ?? DateTime.Today);
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);

        var activeInvoices = _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled);

        var todayInvoices = activeInvoices.Where(i => i.Date == today);
        var salesToday = await todayInvoices.SumAsync(i => (decimal?)i.Total, cancellationToken) ?? 0m;
        var invoicesTodayCount = await todayInvoices.CountAsync(cancellationToken);

        var monthInvoices = activeInvoices.Where(i => i.Date >= monthStart && i.Date <= today);
        var salesThisMonth = await monthInvoices.SumAsync(i => (decimal?)i.Total, cancellationToken) ?? 0m;
        var invoicesThisMonthCount = await monthInvoices.CountAsync(cancellationToken);

        var pendingSalesOrdersCount = await _dbContext.SalesOrders
            .AsNoTracking()
            .CountAsync(
                s => s.Status == SalesOrderStatus.Confirmed
                     || s.Status == SalesOrderStatus.PartiallyDelivered,
                cancellationToken);

        return new DashboardSalesSummary(
            decimal.Round(salesToday, 2),
            invoicesTodayCount,
            decimal.Round(salesThisMonth, 2),
            invoicesThisMonthCount,
            pendingSalesOrdersCount);
    }

    public async Task<DashboardPurchaseSummary> GetPurchaseSummaryAsync(
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        var today = NormalizeDate(asOfDate ?? DateTime.Today);
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);

        var postedReceipts = _dbContext.GoodsReceipts
            .AsNoTracking()
            .Where(g => g.Status == GoodsReceiptStatus.Posted);

        var todayReceipts = postedReceipts.Where(g => g.ReceiptDate == today);
        var purchasesToday = await todayReceipts.SumAsync(g => (decimal?)g.Total, cancellationToken) ?? 0m;
        var grnsTodayCount = await todayReceipts.CountAsync(cancellationToken);

        var monthReceipts = postedReceipts.Where(g => g.ReceiptDate >= monthStart && g.ReceiptDate <= today);
        var purchasesThisMonth = await monthReceipts.SumAsync(g => (decimal?)g.Total, cancellationToken) ?? 0m;
        var grnsThisMonthCount = await monthReceipts.CountAsync(cancellationToken);

        var pendingPurchaseOrdersCount = await _dbContext.PurchaseOrders
            .AsNoTracking()
            .CountAsync(
                p => p.Status == PurchaseOrderStatus.Approved
                     || p.Status == PurchaseOrderStatus.PartiallyReceived,
                cancellationToken);

        return new DashboardPurchaseSummary(
            decimal.Round(purchasesToday, 2),
            grnsTodayCount,
            decimal.Round(purchasesThisMonth, 2),
            grnsThisMonthCount,
            pendingPurchaseOrdersCount);
    }

    public async Task<DashboardInventorySummary> GetInventorySummaryAsync(
        bool includeCost,
        CancellationToken cancellationToken = default)
    {
        var lowStockCount = await (
                from i in _dbContext.Items.AsNoTracking()
                let qty = _dbContext.StockBalances
                    .Where(b => b.ItemId == i.Id)
                    .Sum(b => (decimal?)b.QtyOnHand) ?? 0m
                where i.IsActive && i.ReorderLevel > 0m && qty <= i.ReorderLevel
                select i.Id)
            .CountAsync(cancellationToken);

        var activeBalances =
            from b in _dbContext.StockBalances.AsNoTracking()
            join i in _dbContext.Items.AsNoTracking() on b.ItemId equals i.Id
            join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
            where b.QtyOnHand > 0m
            select new { b.ItemId, b.QtyOnHand, b.AvgCost };

        var stockedItemsCount = await activeBalances
            .Select(x => x.ItemId)
            .Distinct()
            .CountAsync(cancellationToken);

        decimal? stockValue = null;
        if (includeCost)
        {
            var rawValue = await activeBalances
                .SumAsync(x => (decimal?)(x.QtyOnHand * x.AvgCost), cancellationToken) ?? 0m;
            stockValue = decimal.Round(rawValue, 2);
        }

        return new DashboardInventorySummary(
            lowStockCount,
            stockedItemsCount,
            includeCost,
            stockValue);
    }

    public async Task<DashboardFinanceSummary> GetFinanceSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        var customerOpening = await _dbContext.Customers
            .AsNoTracking()
            .SumAsync(c => (decimal?)c.OpeningBalance, cancellationToken) ?? 0m;

        var openInvoicesQuery = _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled && i.Total > i.PaidAmount);

        var unpaidInvoicesTotal = await openInvoicesQuery
            .SumAsync(i => (decimal?)(i.Total - i.PaidAmount), cancellationToken) ?? 0m;

        var openInvoicesCount = await openInvoicesQuery.CountAsync(cancellationToken);

        var supplierOpening = await _dbContext.Suppliers
            .AsNoTracking()
            .SumAsync(s => (decimal?)s.OpeningBalance, cancellationToken) ?? 0m;

        var openPoPayablesQuery = _dbContext.PurchaseOrderPayments
            .AsNoTracking()
            .Where(pp => pp.Status != SupplierPaymentStatus.Cancelled && pp.TotalAmount > pp.PaidAmount);

        var poRemainingTotal = await openPoPayablesQuery
            .SumAsync(pp => (decimal?)(pp.TotalAmount - pp.PaidAmount), cancellationToken) ?? 0m;

        var openPoPayablesCount = await openPoPayablesQuery.CountAsync(cancellationToken);

        var standaloneGrnsQuery = _dbContext.GoodsReceipts
            .AsNoTracking()
            .Where(g => g.Status == GoodsReceiptStatus.Posted
                        && g.Total > g.PaidAmount
                        && (g.PoId == null
                            || !_dbContext.PurchaseOrderPayments.Any(pp =>
                                pp.PoId == g.PoId && pp.Status != SupplierPaymentStatus.Cancelled)));

        var standaloneGrnRemaining = await standaloneGrnsQuery
            .SumAsync(g => (decimal?)(g.Total - g.PaidAmount), cancellationToken) ?? 0m;

        var standaloneGrnCount = await standaloneGrnsQuery.CountAsync(cancellationToken);

        var legacyGrnAllocationsOnPo = await (
                from a in _dbContext.SupplierPaymentAllocations.AsNoTracking()
                join sp in _dbContext.SupplierPayments.AsNoTracking() on a.PaymentId equals sp.Id
                join g in _dbContext.GoodsReceipts.AsNoTracking() on a.GrnId equals g.Id
                where !sp.IsCancelled
                      && sp.PoPaymentId == null
                      && g.PoId != null
                      && _dbContext.PurchaseOrderPayments.Any(pp =>
                          pp.PoId == g.PoId && pp.Status != SupplierPaymentStatus.Cancelled)
                select (decimal?)a.Amount)
            .SumAsync(cancellationToken) ?? 0m;

        var totalReceivable = Math.Max(0m, decimal.Round(customerOpening + unpaidInvoicesTotal, 2));
        var totalPayable = Math.Max(
            0m,
            decimal.Round(supplierOpening + poRemainingTotal + standaloneGrnRemaining - legacyGrnAllocationsOnPo, 2));

        return new DashboardFinanceSummary(
            totalReceivable,
            openInvoicesCount,
            totalPayable,
            openPoPayablesCount + standaloneGrnCount);
    }

    public async Task<IReadOnlyList<DashboardMonthlyTradePoint>> GetSalesVsPurchaseTrendAsync(
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        months = Math.Clamp(months, 1, 24);
        var (startDate, endDate, monthStarts) = BuildMonthWindow(months, asOfDate);

        var salesByMonth = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled && i.Date >= startDate && i.Date <= endDate)
            .GroupBy(i => new { i.Date.Year, i.Date.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Total = g.Sum(i => i.Total)
            })
            .ToListAsync(cancellationToken);

        var purchasesByMonth = await _dbContext.GoodsReceipts
            .AsNoTracking()
            .Where(g => g.Status == GoodsReceiptStatus.Posted && g.ReceiptDate >= startDate && g.ReceiptDate <= endDate)
            .GroupBy(g => new { g.ReceiptDate.Year, g.ReceiptDate.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Total = g.Sum(x => x.Total)
            })
            .ToListAsync(cancellationToken);

        var salesLookup = salesByMonth.ToDictionary(x => (x.Year, x.Month), x => decimal.Round(x.Total, 2));
        var purchaseLookup = purchasesByMonth.ToDictionary(x => (x.Year, x.Month), x => decimal.Round(x.Total, 2));

        return monthStarts
            .Select(m => new DashboardMonthlyTradePoint(
                m.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                salesLookup.GetValueOrDefault((m.Year, m.Month), 0m),
                purchaseLookup.GetValueOrDefault((m.Year, m.Month), 0m)))
            .ToList();
    }

    public async Task<IReadOnlyList<DashboardTopItemRow>> GetTopSellingItemsAsync(
        int take = 10,
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 25);
        months = Math.Clamp(months, 1, 36);
        var (startDate, endDate, _) = BuildMonthWindow(months, asOfDate);

        var topAggregates = await (
                from l in _dbContext.InvoiceLines.AsNoTracking()
                join inv in _dbContext.Invoices.AsNoTracking() on l.InvoiceId equals inv.Id
                where inv.Status != InvoiceStatus.Cancelled
                      && inv.Date >= startDate
                      && inv.Date <= endDate
                group l by l.ItemId
                into g
                select new
                {
                    ItemId = g.Key,
                    QtySoldBase = g.Sum(x => x.QtyBase),
                    SalesAmount = g.Sum(x => x.LineTotal)
                })
            .OrderByDescending(x => x.QtySoldBase)
            .ThenByDescending(x => x.SalesAmount)
            .Take(take)
            .ToListAsync(cancellationToken);

        if (topAggregates.Count == 0)
        {
            return Array.Empty<DashboardTopItemRow>();
        }

        var itemIds = topAggregates.Select(x => x.ItemId).ToArray();

        var itemMeta = await (
                from i in _dbContext.Items.AsNoTracking()
                join u in _dbContext.UnitsOfMeasure.AsNoTracking() on i.BaseUomId equals u.Id into uoms
                from u in uoms.DefaultIfEmpty()
                where itemIds.Contains(i.Id)
                select new
                {
                    i.Id,
                    i.Code,
                    i.Name,
                    BaseUom = u != null ? u.Name : string.Empty
                })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        return topAggregates
            .Select(x =>
            {
                var hasMeta = itemMeta.TryGetValue(x.ItemId, out var meta);
                return new DashboardTopItemRow(
                    x.ItemId,
                    hasMeta ? meta!.Code : $"#{x.ItemId}",
                    hasMeta ? meta!.Name : $"Item #{x.ItemId}",
                    hasMeta ? meta!.BaseUom : string.Empty,
                    decimal.Round(x.QtySoldBase, 4),
                    decimal.Round(x.SalesAmount, 2));
            })
            .ToList();
    }

    public async Task<IReadOnlyList<DashboardTopCustomerRow>> GetTopCustomersAsync(
        int take = 5,
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 20);
        months = Math.Clamp(months, 1, 36);
        var (startDate, endDate, _) = BuildMonthWindow(months, asOfDate);

        var topAggregates = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled
                        && i.Date >= startDate
                        && i.Date <= endDate)
            .GroupBy(i => i.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                InvoiceCount = g.Count(),
                TotalSales = g.Sum(i => i.Total)
            })
            .OrderByDescending(x => x.TotalSales)
            .ThenByDescending(x => x.InvoiceCount)
            .Take(take)
            .ToListAsync(cancellationToken);

        if (topAggregates.Count == 0)
        {
            return Array.Empty<DashboardTopCustomerRow>();
        }

        var customerIds = topAggregates.Select(x => x.CustomerId).ToArray();

        var customerMeta = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Code, c.Name })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        return topAggregates
            .Select(x =>
            {
                var hasMeta = customerMeta.TryGetValue(x.CustomerId, out var meta);
                return new DashboardTopCustomerRow(
                    x.CustomerId,
                    hasMeta ? meta!.Code : $"#{x.CustomerId}",
                    hasMeta ? meta!.Name : $"Customer #{x.CustomerId}",
                    x.InvoiceCount,
                    decimal.Round(x.TotalSales, 2));
            })
            .ToList();
    }

    public async Task<IReadOnlyList<DashboardCategoryStockRow>> GetStockValueByCategoryAsync(
        CancellationToken cancellationToken = default)
    {
        var grouped = await (
                from b in _dbContext.StockBalances.AsNoTracking()
                join i in _dbContext.Items.AsNoTracking() on b.ItemId equals i.Id
                join w in _dbContext.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
                where b.QtyOnHand > 0m
                select new
                {
                    i.CategoryId,
                    b.ItemId,
                    LineValue = b.QtyOnHand * b.AvgCost
                })
            .GroupBy(x => x.CategoryId)
            .Select(g => new
            {
                CategoryId = g.Key,
                ItemCount = g.Select(x => x.ItemId).Distinct().Count(),
                Value = g.Sum(x => x.LineValue)
            })
            .Where(x => x.Value > 0m)
            .OrderByDescending(x => x.Value)
            .ToListAsync(cancellationToken);

        if (grouped.Count == 0)
        {
            return Array.Empty<DashboardCategoryStockRow>();
        }

        var categoryIds = grouped
            .Where(x => x.CategoryId.HasValue)
            .Select(x => x.CategoryId!.Value)
            .ToArray();

        var categoryNames = categoryIds.Length > 0
            ? await _dbContext.ItemCategories
                .AsNoTracking()
                .Where(c => categoryIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Name })
                .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken)
            : new Dictionary<int, string>();

        return grouped
            .Select(x => new DashboardCategoryStockRow(
                x.CategoryId,
                x.CategoryId.HasValue && categoryNames.TryGetValue(x.CategoryId.Value, out var name)
                    ? name
                    : "Uncategorized",
                x.ItemCount,
                decimal.Round(x.Value, 2)))
            .ToList();
    }

    public async Task<DashboardProductionTrend> GetProductionTrendAsync(
        int months = 12,
        DateTime? asOfDate = null,
        CancellationToken cancellationToken = default)
    {
        months = Math.Clamp(months, 1, 24);
        var (startDate, endDate, monthStarts) = BuildMonthWindow(months, asOfDate);

        var monthlyProduction = await _dbContext.ProductionOrders
            .AsNoTracking()
            .Where(p => p.Status == ProductionOrderStatus.Completed
                        && p.OrderDate >= startDate
                        && p.OrderDate <= endDate)
            .GroupBy(p => new { p.OrderDate.Year, p.OrderDate.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                GoodQty = g.Sum(p => p.GoodQtyBase),
                ScrapQty = g.Sum(p => p.ScrapQtyBase),
                CompletedOrders = g.Count()
            })
            .ToListAsync(cancellationToken);

        var activeOrdersCount = await _dbContext.ProductionOrders
            .AsNoTracking()
            .CountAsync(
                p => p.Status == ProductionOrderStatus.Released
                     || p.Status == ProductionOrderStatus.InProgress,
                cancellationToken);

        var lookup = monthlyProduction.ToDictionary(x => (x.Year, x.Month));

        var points = monthStarts
            .Select(m =>
            {
                if (!lookup.TryGetValue((m.Year, m.Month), out var entry))
                {
                    return new DashboardProductionPoint(
                        m.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                        0m,
                        0m,
                        0m,
                        0);
                }

                var good = decimal.Round(entry.GoodQty, 4);
                var scrap = decimal.Round(entry.ScrapQty, 4);
                var total = good + scrap;
                var scrapPercent = total > 0m ? decimal.Round((scrap / total) * 100m, 2) : 0m;

                return new DashboardProductionPoint(
                    m.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                    good,
                    scrap,
                    scrapPercent,
                    entry.CompletedOrders);
            })
            .ToList();

        var totalGood = points.Sum(p => p.GoodQty);
        var totalScrap = points.Sum(p => p.ScrapQty);
        var overallTotal = totalGood + totalScrap;
        var overallScrapPercent = overallTotal > 0m
            ? decimal.Round((totalScrap / overallTotal) * 100m, 2)
            : 0m;

        return new DashboardProductionTrend(
            activeOrdersCount,
            totalGood,
            totalScrap,
            overallScrapPercent,
            points);
    }

    public Task<IReadOnlyList<LowStockRow>> GetLowStockItemsAsync(
        int take = 10,
        CancellationToken cancellationToken = default) =>
        _inventoryReportService.GetLowStockItemsAsync(Math.Clamp(take, 1, 25), cancellationToken);

    private static DateTime NormalizeDate(DateTime value) =>
        DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);

    private static (DateTime StartDate, DateTime EndDate, List<DateTime> MonthStarts) BuildMonthWindow(
        int months,
        DateTime? asOfDate)
    {
        var endDate = NormalizeDate(asOfDate ?? DateTime.Today);
        var currentMonthStart = new DateTime(endDate.Year, endDate.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var startDate = currentMonthStart.AddMonths(-(months - 1));

        var monthStarts = new List<DateTime>(months);
        for (var i = 0; i < months; i++)
        {
            monthStarts.Add(startDate.AddMonths(i));
        }

        return (startDate, endDate, monthStarts);
    }
}
