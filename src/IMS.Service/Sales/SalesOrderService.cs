using IMS.Core.Constants;
using IMS.Core.Domain.Sales;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Sales;

/// <summary>One item entered on a sales order.</summary>
public sealed record SalesOrderLineInput(
    int ItemId,
    int UomId,
    decimal Qty,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal TaxPercent,
    decimal? UnitPricePkr = null);

/// <summary>Identity of a saved sales order.</summary>
public sealed record SalesOrderResult(int Id, string SoNo);

/// <summary>Customer data for the customer picker and the credit check (plan §8.5).</summary>
public sealed record SalesCustomerOption(
    int Id,
    string Code,
    string Name,
    decimal CreditLimit,
    decimal Outstanding,
    int PaymentTermsDays,
    string Country = "Pakistan",
    string CurrencyCode = "PKR");

public sealed record CustomerCreditSnapshot(
    int CustomerId,
    string Customer,
    decimal Outstanding,
    decimal CreditLimit,
    int PaymentTermsDays)
{
    /// <summary>True when the customer has a credit limit and the open receivable is already above it.</summary>
    public bool IsOverLimit => CreditLimit > 0m && Outstanding > CreditLimit;
}

public sealed record SalesOrderLineRow(
    int Id,
    int ItemId,
    string Code,
    string Name,
    int UomId,
    string Uom,
    string BaseUom,
    decimal FactorToBase,
    decimal Qty,
    decimal QtyBase,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal TaxPercent,
    decimal LineTotal,
    decimal DeliveredQtyBase,
    decimal PendingQtyBase,
    decimal AvailableQtyBase,
    decimal ShortfallQtyBase,
    decimal UnitPriceFc = 0m,
    decimal LineTotalFc = 0m)
{
    public decimal DeliveredQty => FactorToBase > 0 ? decimal.Round(DeliveredQtyBase / FactorToBase, 4) : DeliveredQtyBase;

    public decimal PendingQty => FactorToBase > 0 ? decimal.Round(PendingQtyBase / FactorToBase, 4) : PendingQtyBase;

    public decimal AvailableQty => FactorToBase > 0 ? decimal.Round(AvailableQtyBase / FactorToBase, 4) : AvailableQtyBase;

    public decimal ShortfallQty => FactorToBase > 0 ? decimal.Round(ShortfallQtyBase / FactorToBase, 4) : ShortfallQtyBase;

    public bool HasShortfall => ShortfallQtyBase > 0m;

    public string LineStatus =>
        DeliveredQtyBase <= 0m
            ? "Pending"
            : PendingQtyBase <= 0m
                ? "Delivered"
                : "Partial";
}

public sealed record SalesOrderDeliverySummary(
    int Id,
    string DeliveryNo,
    DateTime Date,
    string Warehouse,
    StockDocumentStatus Status,
    decimal Total);

public sealed record SalesOrderInvoiceSummary(
    int Id,
    string InvoiceNo,
    DateTime Date,
    DateTime DueDate,
    InvoiceStatus Status,
    decimal Total,
    decimal PaidAmount)
{
    public decimal Outstanding => decimal.Round(Total - PaidAmount, 2);
}

public sealed record SalesOrderDetails(
    int Id,
    string SoNo,
    int CustomerId,
    string Customer,
    string CustomerCode,
    string? CustomerPhone,
    string? CustomerAddress,
    string? CustomerTaxNo,
    DateTime OrderDate,
    DateTime? DeliveryDate,
    SalesOrderStatus Status,
    decimal SubTotal,
    decimal TaxTotal,
    decimal Total,
    string? Remarks,
    int? ConfirmedByUserId,
    string? ConfirmedByName,
    DateTime? ConfirmedAtUtc,
    CustomerCreditSnapshot Credit,
    IReadOnlyList<SalesOrderLineRow> Lines,
    TradeScope OrderScope = TradeScope.National,
    string Country = "Pakistan",
    string CurrencyCode = "PKR",
    decimal TotalFc = 0m,
    decimal SubTotalFc = 0m,
    decimal TaxTotalFc = 0m,
    IReadOnlyList<SalesOrderDeliverySummary> Deliveries = null!,
    IReadOnlyList<SalesOrderInvoiceSummary> Invoices = null!)
{
    /// <summary>True when at least one ordered line cannot be covered from finished goods stock.</summary>
    public bool HasShortfall => Lines.Any(l => l.HasShortfall);

    public IReadOnlyList<SalesOrderDeliverySummary> DeliveryList =>
        Deliveries ?? Array.Empty<SalesOrderDeliverySummary>();

    public IReadOnlyList<SalesOrderInvoiceSummary> InvoiceList =>
        Invoices ?? Array.Empty<SalesOrderInvoiceSummary>();
}

/// <summary>One unit an item can be sold in, with its factor to the base unit.</summary>
public sealed record SalesItemUomOption(int Id, string Name, decimal FactorToBase);

/// <summary>Item data for the sales order entry grid, with finished goods availability.</summary>
public sealed record SalesItemOption(
    int Id,
    string Code,
    string Name,
    int BaseUomId,
    string BaseUom,
    int DefaultUomId,
    decimal SalePrice,
    decimal AvailableQtyBase,
    IReadOnlyList<SalesItemUomOption> Uoms);

public sealed record SalesOrderListRow(
    int Id,
    string SoNo,
    DateTime OrderDate,
    DateTime? DeliveryDate,
    string Customer,
    string Status,
    decimal Total,
    int LineCount,
    string OrderScope = "National (Local)",
    string CurrencyCode = "PKR",
    decimal TotalFc = 0m);

public sealed class SalesOrderSearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int? CustomerId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface ISalesOrderService
{
    Task<SalesOrderResult> CreateAsync(
        int customerId,
        DateTime orderDate,
        DateTime? deliveryDate,
        string? remarks,
        IReadOnlyList<SalesOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null,
        int? confirmerUserId = null);

    /// <summary>Replaces the header and lines of an undelivered order.</summary>
    Task<SalesOrderResult> UpdateAsync(
        int id,
        int customerId,
        DateTime orderDate,
        DateTime? deliveryDate,
        string? remarks,
        IReadOnlyList<SalesOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null);

    /// <summary>
    /// Confirms a draft order. The credit limit is checked first (plan §8.5); stock availability is
    /// advisory only and is shown as a shortfall on the screen.
    /// </summary>
    Task ConfirmAsync(int id, int confirmerUserId, CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task<SalesOrderDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<SalesOrderListRow>> SearchAsync(
        SalesOrderSearchQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>Active finished goods items with their sales units and finished goods availability.</summary>
    Task<IReadOnlyList<SalesItemOption>> GetItemOptionsAsync(
        int? excludeOrderId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SalesCustomerOption>> GetCustomerOptionsAsync(
        int? excludeOrderId = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Sales orders (plan §8.5): Draft → Confirmed → (Partially)Delivered → Invoiced → Paid, or Cancelled
/// while nothing has been delivered. Totals are always calculated here, never taken from the browser.
/// </summary>
public class SalesOrderService : ISalesOrderService
{
    private const int MaxLines = 500;

    private readonly AppDbContext _dbContext;
    private readonly IDocumentSequenceService _documentSequence;

    public SalesOrderService(
        AppDbContext dbContext,
        IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _documentSequence = documentSequence;
    }

    public async Task<SalesOrderResult> CreateAsync(
        int customerId,
        DateTime orderDate,
        DateTime? deliveryDate,
        string? remarks,
        IReadOnlyList<SalesOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null,
        int? confirmerUserId = null)
    {
        var customer = await EnsureActiveCustomerAsync(customerId, cancellationToken);
        ValidateDates(orderDate, deliveryDate);

        var (normCountry, normCurrency) = NormalizeTrade(orderScope, country, currencyCode);
        var built = await BuildLinesAsync(lines, normCurrency, cancellationToken);

        var order = new SalesOrder
        {
            CustomerId = customerId,
            OrderDate = orderDate.Date,
            DeliveryDate = deliveryDate?.Date,
            Status = SalesOrderStatus.Confirmed,
            OrderScope = orderScope,
            Country = normCountry,
            CurrencyCode = normCurrency,
            Remarks = Trim(remarks, 500),
            ConfirmedByUserId = confirmerUserId,
            ConfirmedAtUtc = DateTime.UtcNow
        };

        ApplyTotals(order, built, normCurrency, totalPkr);
        await EnsureCreditLimitAsync(customer, order.Total, excludeOrderId: null, cancellationToken);
        AddLines(order, built);

        // The document number and the order are saved together, so a failed save never burns a number
        // and two users never receive the same one (plan §8.7).
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var soNo = await _documentSequence.NextAsync(
                DocumentTypes.SalesOrder,
                DocumentTypes.SalesOrder,
                orderDate,
                cancellationToken);

            order.SoNo = soNo;

            _dbContext.SalesOrders.Add(order);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new SalesOrderResult(order.Id, soNo);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The sales order number was taken by another user. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<SalesOrderResult> UpdateAsync(
        int id,
        int customerId,
        DateTime orderDate,
        DateTime? deliveryDate,
        string? remarks,
        IReadOnlyList<SalesOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null)
    {
        var order = await _dbContext.SalesOrders
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The sales order was not found.");
        }

        if (order.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Confirmed))
        {
            throw new BusinessException("Only an undelivered sales order can be edited.");
        }

        var hasDeliveries = await _dbContext.Deliveries
            .AnyAsync(
                d => d.SoId == order.Id && d.Status != StockDocumentStatus.Cancelled,
                cancellationToken);

        if (hasDeliveries)
        {
            throw new BusinessException(
                "This sales order has deliveries and can no longer be edited.");
        }

        var customer = await EnsureActiveCustomerAsync(customerId, cancellationToken);
        ValidateDates(orderDate, deliveryDate);

        var (normCountry, normCurrency) = NormalizeTrade(orderScope, country, currencyCode);
        var built = await BuildLinesAsync(lines, normCurrency, cancellationToken);

        order.CustomerId = customerId;
        order.OrderDate = orderDate.Date;
        order.DeliveryDate = deliveryDate?.Date;
        order.OrderScope = orderScope;
        order.Country = normCountry;
        order.CurrencyCode = normCurrency;
        order.Remarks = Trim(remarks, 500);

        _dbContext.SalesOrderLines.RemoveRange(order.Lines);
        order.Lines.Clear();
        ApplyTotals(order, built, normCurrency, totalPkr);
        await EnsureCreditLimitAsync(customer, order.Total, excludeOrderId: order.Id, cancellationToken);
        AddLines(order, built);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new SalesOrderResult(order.Id, order.SoNo);
    }

    public async Task ConfirmAsync(int id, int confirmerUserId, CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.SalesOrders
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The sales order was not found.");
        }

        if (order.Status != SalesOrderStatus.Draft)
        {
            throw new BusinessException("Only a draft sales order can be confirmed.");
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == order.CustomerId, cancellationToken);

        if (customer is null)
        {
            throw new BusinessException("The customer was not found.");
        }

        if (!customer.IsActive)
        {
            throw new BusinessException("An inactive customer cannot be used on a sales order.");
        }

        var outstanding = await GetOutstandingAsync(order.CustomerId, order.Id, cancellationToken);

        if (customer.CreditLimit > 0m && outstanding + order.Total > customer.CreditLimit)
        {
            throw new BusinessException(
                $"The credit limit is not enough. Outstanding: {outstanding:0.00}, " +
                $"this order: {order.Total:0.00}, credit limit: {customer.CreditLimit:0.00}.");
        }

        order.Status = SalesOrderStatus.Confirmed;
        order.ConfirmedByUserId = confirmerUserId;
        order.ConfirmedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task CancelAsync(int id, CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.SalesOrders
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The sales order was not found.");
        }

        if (order.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Confirmed))
        {
            throw new BusinessException(
                "Only a draft or confirmed sales order can be cancelled.");
        }

        var hasDeliveries = await _dbContext.Deliveries
            .AnyAsync(
                d => d.SoId == order.Id && d.Status != StockDocumentStatus.Cancelled,
                cancellationToken);

        if (hasDeliveries)
        {
            throw new BusinessException(
                "This sales order has deliveries. Cancel those deliveries first.");
        }

        order.Status = SalesOrderStatus.Cancelled;

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<SalesOrderDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.SalesOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == header.CustomerId)
            .Select(c => new { c.Name, c.Code, c.Phone, c.Address, c.TaxNo, c.CreditLimit, c.PaymentTermsDays })
            .FirstOrDefaultAsync(cancellationToken);

        string? confirmedByName = null;
        if (header.ConfirmedByUserId.HasValue)
        {
            confirmedByName = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == header.ConfirmedByUserId.Value)
                .Select(u => (u.FirstName + " " + u.LastName).Trim() != ""
                    ? (u.FirstName + " " + u.LastName).Trim()
                    : u.UserName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var lineData = await _dbContext.SalesOrderLines
            .AsNoTracking()
            .Where(l => l.SoId == id)
            .OrderBy(l => l.Id)
            .Select(l => new
            {
                l.Id,
                l.ItemId,
                l.UomId,
                l.Qty,
                l.QtyBase,
                l.UnitPrice,
                l.UnitPriceFc,
                l.DiscountPercent,
                l.TaxPercent,
                l.LineTotal,
                l.LineTotalFc,
                l.DeliveredQtyBase
            })
            .ToListAsync(cancellationToken);

        var itemIds = lineData.Select(l => l.ItemId).Distinct().ToArray();

        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Code, i.Name, i.BaseUomId })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var uomIds = lineData.Select(l => l.UomId)
            .Concat(items.Values.Select(i => i.BaseUomId))
            .Distinct()
            .ToArray();

        var uoms = await _dbContext.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => uomIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);

        var availability = await GetAvailabilityAsync(itemIds, id, cancellationToken);

        var lines = lineData
            .Select(l =>
            {
                items.TryGetValue(l.ItemId, out var item);
                var baseUomName = item is not null
                    ? uoms.GetValueOrDefault(item.BaseUomId, string.Empty)
                    : string.Empty;
                var factor = l.Qty > 0m ? decimal.Round(l.QtyBase / l.Qty, 6) : 1m;
                var pendingBase = Math.Max(0m, l.QtyBase - l.DeliveredQtyBase);
                var availableBase = availability.GetValueOrDefault(l.ItemId);

                var isBaseCurrency = string.Equals(
                    header.CurrencyCode,
                    CurrencyCatalog.BaseCurrency,
                    StringComparison.OrdinalIgnoreCase);

                return new SalesOrderLineRow(
                    l.Id,
                    l.ItemId,
                    item?.Code ?? string.Empty,
                    item?.Name ?? string.Empty,
                    l.UomId,
                    uoms.GetValueOrDefault(l.UomId, string.Empty),
                    baseUomName,
                    factor,
                    l.Qty,
                    l.QtyBase,
                    l.UnitPrice,
                    l.DiscountPercent,
                    l.TaxPercent,
                    l.LineTotal,
                    l.DeliveredQtyBase,
                    pendingBase,
                    availableBase,
                    Math.Max(0m, l.QtyBase - availableBase),
                    l.UnitPriceFc > 0m || !isBaseCurrency ? l.UnitPriceFc : l.UnitPrice,
                    l.LineTotalFc > 0m || !isBaseCurrency ? l.LineTotalFc : l.LineTotal);
            })
            .ToList();

        var deliveries = await (
                from d in _dbContext.Deliveries.AsNoTracking()
                join w in _dbContext.Warehouses.AsNoTracking() on d.WarehouseId equals w.Id
                where d.SoId == id
                orderby d.Date descending, d.Id descending
                select new SalesOrderDeliverySummary(
                    d.Id,
                    d.DeliveryNo,
                    d.Date,
                    w.Name,
                    d.Status,
                    decimal.Round(
                        _dbContext.DeliveryLines
                            .Where(l => l.DeliveryId == d.Id)
                            .Sum(l => (decimal?)(l.LineTotal * (1m + (l.TaxPercent / 100m)))) ?? 0m,
                        2)))
            .ToListAsync(cancellationToken);

        var invoices = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.SoId == id)
            .OrderByDescending(i => i.Date)
            .ThenByDescending(i => i.Id)
            .Select(i => new SalesOrderInvoiceSummary(
                i.Id,
                i.InvoiceNo,
                i.Date,
                i.DueDate,
                i.Status,
                i.Total,
                i.PaidAmount))
            .ToListAsync(cancellationToken);

        var outstanding = await GetOutstandingAsync(header.CustomerId, id, cancellationToken);

        var credit = new CustomerCreditSnapshot(
            header.CustomerId,
            customer?.Name ?? string.Empty,
            outstanding,
            customer?.CreditLimit ?? 0m,
            customer?.PaymentTermsDays ?? 0);

        return new SalesOrderDetails(
            header.Id,
            header.SoNo,
            header.CustomerId,
            customer?.Name ?? string.Empty,
            customer?.Code ?? string.Empty,
            customer?.Phone,
            customer?.Address,
            customer?.TaxNo,
            header.OrderDate,
            header.DeliveryDate,
            header.Status,
            header.SubTotal,
            header.TaxTotal,
            header.Total,
            header.Remarks,
            header.ConfirmedByUserId,
            confirmedByName,
            header.ConfirmedAtUtc,
            credit,
            lines,
            header.OrderScope,
            header.Country,
            header.CurrencyCode,
            header.TotalFc,
            header.SubTotalFc,
            header.TaxTotalFc,
            deliveries,
            invoices);
    }

    public async Task<IPagedList<SalesOrderListRow>> SearchAsync(
        SalesOrderSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var orders =
            from s in _dbContext.SalesOrders.AsNoTracking()
            join c in _dbContext.Customers on s.CustomerId equals c.Id
            select new { s, CustomerName = c.Name };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var pattern = $"%{search}%";
            orders = orders.Where(x =>
                EF.Functions.ILike(x.s.SoNo, pattern)
                || EF.Functions.ILike(x.CustomerName, pattern)
                || (x.s.Remarks != null && EF.Functions.ILike(x.s.Remarks, pattern)));
        }

        if (Enum.TryParse<SalesOrderStatus>(query.Status, ignoreCase: true, out var status))
        {
            orders = orders.Where(x => x.s.Status == status);
        }

        if (query.CustomerId.HasValue)
        {
            orders = orders.Where(x => x.s.CustomerId == query.CustomerId.Value);
        }

        orders = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("sono", "asc") => orders.OrderBy(x => x.s.SoNo),
            ("sono", _) => orders.OrderByDescending(x => x.s.SoNo),
            ("customer", "asc") => orders.OrderBy(x => x.CustomerName).ThenBy(x => x.s.SoNo),
            ("customer", _) => orders.OrderByDescending(x => x.CustomerName).ThenBy(x => x.s.SoNo),
            ("status", "asc") => orders.OrderBy(x => x.s.Status).ThenBy(x => x.s.OrderDate),
            ("status", _) => orders.OrderByDescending(x => x.s.Status).ThenByDescending(x => x.s.OrderDate),
            ("total", "asc") => orders.OrderBy(x => x.s.Total).ThenBy(x => x.s.SoNo),
            ("total", _) => orders.OrderByDescending(x => x.s.Total).ThenBy(x => x.s.SoNo),
            ("deliverydate", "asc") => orders.OrderBy(x => x.s.DeliveryDate).ThenBy(x => x.s.Id),
            ("deliverydate", _) => orders.OrderByDescending(x => x.s.DeliveryDate).ThenByDescending(x => x.s.Id),
            ("orderdate", "asc") => orders.OrderBy(x => x.s.OrderDate).ThenBy(x => x.s.Id),
            _ => orders.OrderByDescending(x => x.s.OrderDate).ThenByDescending(x => x.s.Id)
        };

        var page = await orders
            .Select(x => new
            {
                x.s.Id,
                x.s.SoNo,
                x.s.OrderDate,
                x.s.DeliveryDate,
                x.CustomerName,
                x.s.Status,
                x.s.Total,
                x.s.OrderScope,
                x.s.CurrencyCode,
                x.s.TotalFc,
                LineCount = _dbContext.SalesOrderLines.Count(l => l.SoId == x.s.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new SalesOrderListRow(
                x.Id,
                x.SoNo,
                x.OrderDate,
                x.DeliveryDate,
                x.CustomerName,
                x.Status.DisplayName(),
                x.Total,
                x.LineCount,
                x.OrderScope.DisplayName(),
                x.CurrencyCode,
                x.TotalFc))
            .ToList();

        return PagedList<SalesOrderListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public async Task<IReadOnlyList<SalesItemOption>> GetItemOptionsAsync(
        int? excludeOrderId = null,
        CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive && i.ItemType == ItemType.Finished)
            .OrderBy(i => i.Code)
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                i.BaseUomId,
                BaseUomName = i.BaseUom != null ? i.BaseUom.Name : string.Empty,
                i.SalesUomId,
                i.SalePrice
            })
            .ToListAsync(cancellationToken);

        var itemIds = items.Select(i => i.Id).ToArray();

        var conversions = await (
                from c in _dbContext.ItemUoms.AsNoTracking()
                join u in _dbContext.UnitsOfMeasure on c.UomId equals u.Id
                where itemIds.Contains(c.ItemId)
                select new { c.ItemId, u.Id, u.Name, c.FactorToBase })
            .ToListAsync(cancellationToken);

        var availability = await GetAvailabilityAsync(itemIds, excludeOrderId, cancellationToken);

        return items
            .Select(item =>
            {
                var uoms = new List<SalesItemUomOption>
                {
                    new(item.BaseUomId, item.BaseUomName, 1m)
                };

                uoms.AddRange(conversions
                    .Where(c => c.ItemId == item.Id && c.Id != item.BaseUomId)
                    .OrderBy(c => c.FactorToBase)
                    .Select(c => new SalesItemUomOption(c.Id, c.Name, c.FactorToBase)));

                var defaultUomId = item.SalesUomId.HasValue
                                   && uoms.Any(u => u.Id == item.SalesUomId.Value)
                    ? item.SalesUomId.Value
                    : item.BaseUomId;

                return new SalesItemOption(
                    item.Id,
                    item.Code,
                    item.Name,
                    item.BaseUomId,
                    item.BaseUomName,
                    defaultUomId,
                    item.SalePrice,
                    availability.GetValueOrDefault(item.Id),
                    uoms);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<SalesCustomerOption>> GetCustomerOptionsAsync(
        int? excludeOrderId = null,
        CancellationToken cancellationToken = default)
    {
        var customers = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.Code,
                c.Name,
                c.CreditLimit,
                c.OpeningBalance,
                c.PaymentTermsDays,
                c.Country,
                c.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        var unpaidInvoices = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled)
            .Where(i => !excludeOrderId.HasValue || i.SoId != excludeOrderId.Value)
            .GroupBy(i => i.CustomerId)
            .Select(g => new { CustomerId = g.Key, Total = g.Sum(i => i.Total - i.PaidAmount) })
            .ToDictionaryAsync(x => x.CustomerId, x => x.Total, cancellationToken);

        return customers
            .Select(c => new SalesCustomerOption(
                c.Id,
                c.Code,
                c.Name,
                c.CreditLimit,
                c.OpeningBalance + unpaidInvoices.GetValueOrDefault(c.Id),
                c.PaymentTermsDays,
                c.Country,
                c.CurrencyCode))
            .ToList();
    }

    /// <summary>
    /// Finished goods stock minus what other confirmed orders still have to deliver (plan §8.5).
    /// The current order is left out so editing a draft does not count it twice.
    /// </summary>
    private async Task<Dictionary<int, decimal>> GetAvailabilityAsync(
        IReadOnlyCollection<int> itemIds,
        int? excludeOrderId,
        CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return new Dictionary<int, decimal>();
        }

        var ids = itemIds.Distinct().ToArray();

        var onHand = await (
                from b in _dbContext.StockBalances.AsNoTracking()
                join w in _dbContext.Warehouses on b.WarehouseId equals w.Id
                where ids.Contains(b.ItemId) && w.Type == WarehouseType.FinishedGoods
                group b by b.ItemId
                into g
                select new { ItemId = g.Key, Qty = g.Sum(b => b.QtyOnHand) })
            .ToDictionaryAsync(x => x.ItemId, x => x.Qty, cancellationToken);

        var committed = await _dbContext.SalesOrderLines
            .AsNoTracking()
            .Where(l => ids.Contains(l.ItemId)
                        && (l.So!.Status == SalesOrderStatus.Confirmed
                            || l.So.Status == SalesOrderStatus.PartiallyDelivered)
                        && (!excludeOrderId.HasValue || l.SoId != excludeOrderId.Value))
            .GroupBy(l => l.ItemId)
            .Select(g => new { ItemId = g.Key, Qty = g.Sum(l => l.QtyBase - l.DeliveredQtyBase) })
            .ToDictionaryAsync(x => x.ItemId, x => x.Qty, cancellationToken);

        return ids.ToDictionary(
            id => id,
            id => onHand.GetValueOrDefault(id) - committed.GetValueOrDefault(id));
    }

    /// <summary>
    /// Receivable from the customer master plus every unpaid invoice (plan §8.5: opening + invoices
    /// − payments). Undelivered orders are not a receivable yet, so they are not counted.
    /// </summary>
    private async Task<decimal> GetOutstandingAsync(
        int customerId,
        int? excludeOrderId,
        CancellationToken cancellationToken)
    {
        var opening = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == customerId)
            .Select(c => c.OpeningBalance)
            .FirstOrDefaultAsync(cancellationToken);

        var unpaid = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.CustomerId == customerId
                        && (!excludeOrderId.HasValue || i.SoId != excludeOrderId.Value)
                        && i.Status != InvoiceStatus.Cancelled)
            .SumAsync(i => (decimal?)(i.Total - i.PaidAmount), cancellationToken) ?? 0m;

        return decimal.Round(opening + unpaid, 2);
    }

    private async Task<List<BuiltLine>> BuildLinesAsync(
        IReadOnlyList<SalesOrderLineInput> lines,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            throw new BusinessException("Add at least one item to the sales order.");
        }

        if (lines.Count > MaxLines)
        {
            throw new BusinessException($"A maximum of {MaxLines} sales order lines can be saved at once.");
        }

        foreach (var line in lines)
        {
            if (line.Qty <= 0)
            {
                throw new BusinessException("Ordered quantity must be greater than zero.");
            }

            if (line.UnitPrice < 0)
            {
                throw new BusinessException("Unit price cannot be negative.");
            }

            if (line.DiscountPercent is < 0 or > 100)
            {
                throw new BusinessException("Discount percentage must be between 0 and 100.");
            }

            if (line.TaxPercent is < 0 or > 100)
            {
                throw new BusinessException("Tax percentage must be between 0 and 100.");
            }

            EntryLimits.Qty(line.Qty, "Ordered quantity");
            EntryLimits.UnitPrice(line.UnitPrice);

            if (line.UnitPricePkr.HasValue)
            {
                if (line.UnitPricePkr.Value < 0m)
                {
                    throw new BusinessException("PKR unit price cannot be negative.");
                }

                EntryLimits.UnitPrice(line.UnitPricePkr.Value, "PKR unit price");
            }
        }

        var duplicate = lines
            .GroupBy(l => l.ItemId)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            throw new BusinessException("Each item can appear only once on a sales order.");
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
            throw new BusinessException("An inactive item cannot be sold.");
        }

        if (items.Values.Any(i => i.ItemType != ItemType.Finished))
        {
            throw new BusinessException("Only finished selling items can be added to a sales order.");
        }

        var uomIds = lines.Select(l => l.UomId).Distinct().ToArray();

        var uoms = await _dbContext.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => uomIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);

        if (uoms.Count != uomIds.Length)
        {
            throw new BusinessException("One or more units of measure were not found. Reload the page and try again.");
        }

        var factors = await _dbContext.ItemUoms
            .AsNoTracking()
            .Where(c => itemIds.Contains(c.ItemId) && uomIds.Contains(c.UomId))
            .ToDictionaryAsync(c => (c.ItemId, c.UomId), c => c.FactorToBase, cancellationToken);

        var isBaseCurrency = string.Equals(
            currencyCode,
            CurrencyCatalog.BaseCurrency,
            StringComparison.OrdinalIgnoreCase);

        var built = new List<BuiltLine>(lines.Count);

        foreach (var line in lines)
        {
            var item = items[line.ItemId];

            var factor = line.UomId == item.BaseUomId
                ? 1m
                : factors.TryGetValue((line.ItemId, line.UomId), out var conversion)
                    ? conversion
                    : 0m;

            if (factor <= 0)
            {
                throw new BusinessException(
                    $"The unit '{uoms[line.UomId]}' is not defined for item '{item.Code}'.");
            }

            var unitPriceFc = line.UnitPrice;
            var grossFc = decimal.Round(line.Qty * unitPriceFc, 2);
            var lineTotalFc = decimal.Round(grossFc * (1m - (line.DiscountPercent / 100m)), 2);
            var taxAmountFc = decimal.Round(lineTotalFc * line.TaxPercent / 100m, 2);

            var unitPricePkr = isBaseCurrency ? unitPriceFc : (line.UnitPricePkr ?? 0m);
            var grossPkr = isBaseCurrency ? grossFc : decimal.Round(line.Qty * unitPricePkr, 2);
            var lineTotalPkr = isBaseCurrency
                ? lineTotalFc
                : decimal.Round(grossPkr * (1m - (line.DiscountPercent / 100m)), 2);
            var taxAmountPkr = isBaseCurrency
                ? taxAmountFc
                : decimal.Round(lineTotalPkr * line.TaxPercent / 100m, 2);

            built.Add(new BuiltLine(
                line.ItemId,
                line.UomId,
                line.Qty,
                decimal.Round(line.Qty * factor, 4),
                unitPricePkr,
                unitPriceFc,
                line.DiscountPercent,
                line.TaxPercent,
                lineTotalPkr,
                lineTotalFc,
                taxAmountPkr,
                taxAmountFc,
                line.UnitPricePkr.HasValue));
        }

        return built;
    }

    private async Task<CustomerInfo> EnsureActiveCustomerAsync(int customerId, CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == customerId)
            .Select(c => new CustomerInfo(c.Id, c.IsActive, c.CreditLimit))
            .FirstOrDefaultAsync(cancellationToken);

        if (customer is null)
        {
            throw new BusinessException("The customer was not found.");
        }

        if (!customer.IsActive)
        {
            throw new BusinessException("An inactive customer cannot be used on a sales order.");
        }

        return customer;
    }

    private async Task EnsureCreditLimitAsync(
        CustomerInfo customer,
        decimal orderTotalPkr,
        int? excludeOrderId,
        CancellationToken cancellationToken)
    {
        if (customer.CreditLimit <= 0m)
        {
            return;
        }

        var outstanding = await GetOutstandingAsync(customer.Id, excludeOrderId, cancellationToken);

        if (outstanding + orderTotalPkr > customer.CreditLimit)
        {
            throw new BusinessException(
                $"The credit limit is not enough. Outstanding: {outstanding:0.00}, " +
                $"this order: {orderTotalPkr:0.00}, credit limit: {customer.CreditLimit:0.00}.");
        }
    }

    private static void ValidateDates(DateTime orderDate, DateTime? deliveryDate)
    {
        if (orderDate == default)
        {
            throw new BusinessException("Enter the order date.");
        }

        if (deliveryDate.HasValue && deliveryDate.Value.Date < orderDate.Date)
        {
            throw new BusinessException("The delivery date cannot be before the order date.");
        }
    }

    private static (string Country, string CurrencyCode) NormalizeTrade(
        TradeScope orderScope,
        string? country,
        string? currencyCode)
    {
        var normCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? CurrencyCatalog.BaseCurrency
            : currencyCode.Trim().ToUpperInvariant() is var cc && cc.Length <= 10 ? cc : cc[..10];

        var normCountry = string.IsNullOrWhiteSpace(country)
            ? (orderScope == TradeScope.National ? CurrencyCatalog.BaseCountry : "Other")
            : country.Trim() is var c && c.Length <= 80 ? c : c[..80];

        return (normCountry, normCurrency);
    }

    private static void ApplyTotals(
        SalesOrder order,
        IReadOnlyList<BuiltLine> lines,
        string currencyCode,
        decimal? totalPkr)
    {
        var subTotalFc = lines.Sum(l => l.LineTotalFc);
        var taxTotalFc = lines.Sum(l => l.TaxAmountFc);
        var totalFc = subTotalFc + taxTotalFc;

        if (string.Equals(currencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            order.SubTotal = subTotalFc;
            order.TaxTotal = taxTotalFc;
            order.Total = totalFc;
            order.SubTotalFc = subTotalFc;
            order.TaxTotalFc = taxTotalFc;
            order.TotalFc = totalFc;

            EntryLimits.Total(order.Total, "The order total");
            return;
        }

        order.SubTotalFc = subTotalFc;
        order.TaxTotalFc = taxTotalFc;
        order.TotalFc = totalFc;

        // Primary path: PKR prices entered on each line.
        if (lines.All(l => l.HasExplicitPkr))
        {
            if (lines.Any(l => l.UnitPriceFc > 0m && l.UnitPricePkr <= 0m))
            {
                throw new BusinessException(
                    $"Enter the {CurrencyCatalog.BaseCurrency} unit price for every international line.");
            }

            order.SubTotal = lines.Sum(l => l.LineTotalPkr);
            order.TaxTotal = lines.Sum(l => l.TaxAmountPkr);
            order.Total = order.SubTotal + order.TaxTotal;

            EntryLimits.Total(order.Total, "The PKR total");
            return;
        }

        // Fallback when an API/test caller passes header-level totalPkr without line-level UnitPricePkr.
        if (!totalPkr.HasValue || totalPkr.Value <= 0m)
        {
            throw new BusinessException(
                $"Enter the {CurrencyCatalog.BaseCurrency} unit price for every international line.");
        }

        var roundedPkr = decimal.Round(totalPkr.Value, 2);
        EntryLimits.Total(roundedPkr, "The PKR total");

        order.Total = roundedPkr;
        order.TaxTotal = totalFc > 0m ? decimal.Round(roundedPkr * (taxTotalFc / totalFc), 2) : 0m;
        order.SubTotal = roundedPkr - order.TaxTotal;
    }

    private static void AddLines(SalesOrder order, IReadOnlyList<BuiltLine> lines)
    {
        foreach (var line in lines)
        {
            order.Lines.Add(new SalesOrderLine
            {
                ItemId = line.ItemId,
                UomId = line.UomId,
                Qty = line.Qty,
                QtyBase = line.QtyBase,
                UnitPrice = line.UnitPricePkr,
                UnitPriceFc = line.UnitPriceFc,
                DiscountPercent = line.DiscountPercent,
                TaxPercent = line.TaxPercent,
                LineTotal = line.LineTotalPkr,
                LineTotalFc = line.LineTotalFc
            });
        }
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

    private sealed record CustomerInfo(int Id, bool IsActive, decimal CreditLimit);

    private sealed record BuiltLine(
        int ItemId,
        int UomId,
        decimal Qty,
        decimal QtyBase,
        decimal UnitPricePkr,
        decimal UnitPriceFc,
        decimal DiscountPercent,
        decimal TaxPercent,
        decimal LineTotalPkr,
        decimal LineTotalFc,
        decimal TaxAmountPkr,
        decimal TaxAmountFc,
        bool HasExplicitPkr);
}
