using IMS.Core.Constants;
using IMS.Core.Domain.Purchase;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Purchase;

/// <summary>One item entered on a purchase order.</summary>
public sealed record PurchaseOrderLineInput(
    int ItemId,
    int UomId,
    decimal Qty,
    decimal UnitPrice,
    decimal TaxPercent,
    decimal? UnitPricePkr = null);

/// <summary>Identity of a saved purchase order.</summary>
public sealed record PurchaseOrderResult(int Id, string PoNo);

public sealed record PurchaseOrderLineRow(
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
    decimal TaxPercent,
    decimal LineTotal,
    decimal ReceivedQtyBase,
    decimal PendingQtyBase,
    decimal UnitPriceFc = 0m,
    decimal LineTotalFc = 0m)
{
    public decimal ReceivedQty => FactorToBase > 0 ? decimal.Round(ReceivedQtyBase / FactorToBase, 4) : ReceivedQtyBase;

    public decimal PendingQty => FactorToBase > 0 ? decimal.Round(PendingQtyBase / FactorToBase, 4) : PendingQtyBase;

    public string LineStatus =>
        ReceivedQtyBase <= 0m
            ? "Pending"
            : PendingQtyBase <= 0m
                ? "Received"
                : "Partial";
}

public sealed record PurchaseOrderReceiptSummary(
    int Id,
    string GrnNo,
    DateTime ReceiptDate,
    string Warehouse,
    GoodsReceiptStatus Status,
    decimal Total,
    decimal OtherCharges = 0m);

public sealed record PurchaseOrderExpenseSummary(
    int GrnId,
    string GrnNo,
    GoodsReceiptStatus GrnStatus,
    string ExpenseType,
    string? PartyName,
    string? BillNo,
    decimal Amount,
    string? Remarks);

public sealed record PurchaseOrderDetails(
    int Id,
    string PoNo,
    int SupplierId,
    string Supplier,
    string SupplierCode,
    string? SupplierPhone,
    string? SupplierAddress,
    string? SupplierTaxNo,
    DateTime OrderDate,
    DateTime? ExpectedDate,
    PurchaseOrderStatus Status,
    decimal SubTotal,
    decimal TaxTotal,
    decimal Total,
    string? Remarks,
    int? ApprovedByUserId,
    string? ApprovedByName,
    DateTime? ApprovedAtUtc,
    IReadOnlyList<PurchaseOrderLineRow> Lines,
    IReadOnlyList<PurchaseOrderReceiptSummary> Receipts = null!,
    TradeScope OrderScope = TradeScope.National,
    string Country = "Pakistan",
    string CurrencyCode = "PKR",
    decimal TotalFc = 0m,
    decimal SubTotalFc = 0m,
    decimal TaxTotalFc = 0m,
    IReadOnlyList<PurchaseOrderExpenseSummary> Expenses = null!)
{
    public IReadOnlyList<PurchaseOrderReceiptSummary> ReceiptList =>
        Receipts ?? Array.Empty<PurchaseOrderReceiptSummary>();

    public IReadOnlyList<PurchaseOrderExpenseSummary> ExpenseList =>
        Expenses ?? Array.Empty<PurchaseOrderExpenseSummary>();
}

/// <summary>One unit an item can be purchased in, with its factor to the base unit.</summary>
public sealed record PurchaseItemUomOption(int Id, string Name, decimal FactorToBase);

/// <summary>Item data for the purchase order entry grid.</summary>
public sealed record PurchaseItemOption(
    int Id,
    string Code,
    string Name,
    int BaseUomId,
    string BaseUom,
    int DefaultUomId,
    IReadOnlyList<PurchaseItemUomOption> Uoms);

public sealed record PurchaseOrderListRow(
    int Id,
    string PoNo,
    DateTime OrderDate,
    string Supplier,
    string Status,
    decimal Total,
    int LineCount,
    string? Remarks,
    string OrderScope = "National (Local)",
    string CurrencyCode = "PKR",
    decimal TotalFc = 0m);

public sealed class PurchaseOrderSearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int? SupplierId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IPurchaseOrderService
{
    Task<PurchaseOrderResult> CreateAsync(
        int supplierId,
        DateTime orderDate,
        DateTime? expectedDate,
        string? remarks,
        IReadOnlyList<PurchaseOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null);

    /// <summary>Replaces the header and lines of a draft order.</summary>
    Task<PurchaseOrderResult> UpdateAsync(
        int id,
        int supplierId,
        DateTime orderDate,
        DateTime? expectedDate,
        string? remarks,
        IReadOnlyList<PurchaseOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null);

    Task ApproveAsync(int id, int approverUserId, CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task CloseAsync(int id, CancellationToken cancellationToken = default);

    Task<PurchaseOrderDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<PurchaseOrderListRow>> SearchAsync(
        PurchaseOrderSearchQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>Active items with their purchase units, for the order entry grid.</summary>
    Task<IReadOnlyList<PurchaseItemOption>> GetItemOptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Last purchase price per base unit for each item received from the supplier.</summary>
    Task<IReadOnlyDictionary<int, decimal>> GetLastPurchasePricesAsync(
        int supplierId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Purchase orders (plan §8.4): Draft → Approved → (Partially)Received → Closed, or Cancelled while
/// nothing has been received. Totals are always calculated here, never taken from the browser.
/// </summary>
public class PurchaseOrderService : IPurchaseOrderService
{
    private const int MaxLines = 500;

    private readonly AppDbContext _dbContext;
    private readonly IDocumentSequenceService _documentSequence;
    private readonly ISettingService _settingService;

    public PurchaseOrderService(
        AppDbContext dbContext,
        IDocumentSequenceService documentSequence,
        ISettingService settingService)
    {
        _dbContext = dbContext;
        _documentSequence = documentSequence;
        _settingService = settingService;
    }

    public async Task<PurchaseOrderResult> CreateAsync(
        int supplierId,
        DateTime orderDate,
        DateTime? expectedDate,
        string? remarks,
        IReadOnlyList<PurchaseOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null)
    {
        await EnsureActiveSupplierAsync(supplierId, cancellationToken);
        ValidateDates(orderDate, expectedDate);

        var (normCountry, normCurrency) = NormalizeTrade(orderScope, country, currencyCode);
        var built = await BuildLinesAsync(lines, normCurrency, cancellationToken);

        // The document number and the order are saved together, so a failed save never burns a number
        // and two users never receive the same one (plan §8.7).
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var poNo = await _documentSequence.NextAsync(
                DocumentTypes.PurchaseOrder,
                DocumentTypes.PurchaseOrder,
                orderDate,
                cancellationToken);

            var order = new PurchaseOrder
            {
                PoNo = poNo,
                SupplierId = supplierId,
                OrderDate = orderDate.Date,
                ExpectedDate = expectedDate?.Date,
                Status = PurchaseOrderStatus.Approved,
                OrderScope = orderScope,
                Country = normCountry,
                CurrencyCode = normCurrency,
                Remarks = Trim(remarks, 500)
            };

            ApplyTotals(order, built, normCurrency, totalPkr);
            AddLines(order, built);

            _dbContext.PurchaseOrders.Add(order);
            await _dbContext.SaveChangesAsync(cancellationToken);

            _dbContext.PurchaseOrderPayments.Add(new PurchaseOrderPayment
            {
                PoId = order.Id,
                SupplierId = order.SupplierId,
                OrderAmount = order.Total,
                SupplierExpenseAmount = 0m,
                TotalAmount = order.Total,
                PaidAmount = 0m,
                Status = SupplierPaymentStatus.Pending
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new PurchaseOrderResult(order.Id, poNo);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The purchase order number was taken by another user. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<PurchaseOrderResult> UpdateAsync(
        int id,
        int supplierId,
        DateTime orderDate,
        DateTime? expectedDate,
        string? remarks,
        IReadOnlyList<PurchaseOrderLineInput> lines,
        CancellationToken cancellationToken = default,
        TradeScope orderScope = TradeScope.National,
        string? country = null,
        string? currencyCode = null,
        decimal? totalPkr = null)
    {
        var order = await _dbContext.PurchaseOrders
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The purchase order was not found.");
        }

        if (order.Status != PurchaseOrderStatus.Draft)
        {
            throw new BusinessException("Once created, a purchase order cannot be edited.");
        }

        await EnsureActiveSupplierAsync(supplierId, cancellationToken);
        ValidateDates(orderDate, expectedDate);

        var (normCountry, normCurrency) = NormalizeTrade(orderScope, country, currencyCode);
        var built = await BuildLinesAsync(lines, normCurrency, cancellationToken);

        order.SupplierId = supplierId;
        order.OrderDate = orderDate.Date;
        order.ExpectedDate = expectedDate?.Date;
        order.OrderScope = orderScope;
        order.Country = normCountry;
        order.CurrencyCode = normCurrency;
        order.Remarks = Trim(remarks, 500);

        // Rebuild the lines: a draft order is the only place where they can still change.
        _dbContext.PurchaseOrderLines.RemoveRange(order.Lines);
        order.Lines.Clear();
        ApplyTotals(order, built, normCurrency, totalPkr);
        AddLines(order, built);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new PurchaseOrderResult(order.Id, order.PoNo);
    }

    public async Task ApproveAsync(int id, int approverUserId, CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.PurchaseOrders
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The purchase order was not found.");
        }

        if (order.Status != PurchaseOrderStatus.Draft)
        {
            throw new BusinessException("Only a draft purchase order can be approved.");
        }

        var separateApproverRequired = await _settingService.GetBooleanAsync(
            SettingNames.PurchaseRequireSeparateApprover,
            defaultValue: false);

        if (separateApproverRequired
            && order.CreatedByUserId.HasValue
            && order.CreatedByUserId.Value == approverUserId)
        {
            throw new BusinessException(
                "This purchase order must be approved by a different user than the one who created it.");
        }

        order.Status = PurchaseOrderStatus.Approved;
        order.ApprovedByUserId = approverUserId;
        order.ApprovedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task CancelAsync(int id, CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.PurchaseOrders
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The purchase order was not found.");
        }

        if (order.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Approved))
        {
            throw new BusinessException("Only a draft or approved purchase order can be cancelled.");
        }

        var hasReceipts = await _dbContext.GoodsReceipts
            .AnyAsync(
                g => g.PoId == order.Id && g.Status != GoodsReceiptStatus.Cancelled,
                cancellationToken);

        if (hasReceipts)
        {
            throw new BusinessException(
                "This purchase order has goods receipts. Cancel or reverse those receipts first.");
        }

        var poPayment = await _dbContext.PurchaseOrderPayments
            .FirstOrDefaultAsync(p => p.PoId == order.Id, cancellationToken);

        if (poPayment is not null && poPayment.PaidAmount > 0m)
        {
            throw new BusinessException(
                "This purchase order has supplier payments recorded against it. Cancel those payments first.");
        }

        order.Status = PurchaseOrderStatus.Cancelled;

        if (poPayment is not null && poPayment.Status != SupplierPaymentStatus.Cancelled)
        {
            poPayment.Status = SupplierPaymentStatus.Cancelled;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task CloseAsync(int id, CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.PurchaseOrders
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The purchase order was not found.");
        }

        if (order.Status is not (PurchaseOrderStatus.Received or PurchaseOrderStatus.PartiallyReceived))
        {
            throw new BusinessException(
                "Only a received or partially received purchase order can be closed.");
        }

        order.Status = PurchaseOrderStatus.Closed;

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<PurchaseOrderDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.PurchaseOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == header.SupplierId)
            .Select(s => new { s.Name, s.Code, s.Phone, s.Address, s.TaxNo })
            .FirstOrDefaultAsync(cancellationToken);

        string? approvedByName = null;
        if (header.ApprovedByUserId.HasValue)
        {
            approvedByName = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == header.ApprovedByUserId.Value)
                .Select(u => (u.FirstName + " " + u.LastName).Trim() != "" ? (u.FirstName + " " + u.LastName).Trim() : u.UserName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var lineData = await _dbContext.PurchaseOrderLines
            .AsNoTracking()
            .Where(l => l.PoId == id)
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
                l.TaxPercent,
                l.LineTotal,
                l.LineTotalFc,
                l.ReceivedQtyBase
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

        var lines = lineData
            .Select(l =>
            {
                items.TryGetValue(l.ItemId, out var item);
                var baseUomName = item is not null
                    ? uoms.GetValueOrDefault(item.BaseUomId, string.Empty)
                    : string.Empty;
                var factor = l.Qty > 0m ? decimal.Round(l.QtyBase / l.Qty, 6) : 1m;
                var pendingBase = Math.Max(0m, l.QtyBase - l.ReceivedQtyBase);

                return new PurchaseOrderLineRow(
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
                    l.TaxPercent,
                    l.LineTotal,
                    l.ReceivedQtyBase,
                    pendingBase,
                    l.UnitPriceFc > 0m || !string.Equals(header.CurrencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase) ? l.UnitPriceFc : l.UnitPrice,
                    l.LineTotalFc > 0m || !string.Equals(header.CurrencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase) ? l.LineTotalFc : l.LineTotal);
            })
            .ToList();

        var receipts = await (
                from g in _dbContext.GoodsReceipts.AsNoTracking()
                join w in _dbContext.Warehouses.AsNoTracking() on g.WarehouseId equals w.Id
                where g.PoId == id
                orderby g.ReceiptDate descending, g.Id descending
                select new PurchaseOrderReceiptSummary(
                    g.Id,
                    g.GrnNo,
                    g.ReceiptDate,
                    w.Name,
                    g.Status,
                    g.Total,
                    g.OtherCharges))
            .ToListAsync(cancellationToken);

        var expenses = await (
                from e in _dbContext.GoodsReceiptExpenses.AsNoTracking()
                join g in _dbContext.GoodsReceipts.AsNoTracking() on e.GrnId equals g.Id
                join et in _dbContext.ExpenseTypes.AsNoTracking() on e.ExpenseTypeId equals et.Id
                where g.PoId == id
                orderby g.ReceiptDate descending, g.Id descending, e.Id
                select new PurchaseOrderExpenseSummary(
                    g.Id,
                    g.GrnNo,
                    g.Status,
                    et.Name,
                    e.PartyName,
                    e.BillNo,
                    e.Amount,
                    e.Remarks))
            .ToListAsync(cancellationToken);

        return new PurchaseOrderDetails(
            header.Id,
            header.PoNo,
            header.SupplierId,
            supplier?.Name ?? string.Empty,
            supplier?.Code ?? string.Empty,
            supplier?.Phone,
            supplier?.Address,
            supplier?.TaxNo,
            header.OrderDate,
            header.ExpectedDate,
            header.Status,
            header.SubTotal,
            header.TaxTotal,
            header.Total,
            header.Remarks,
            header.ApprovedByUserId,
            approvedByName,
            header.ApprovedAtUtc,
            lines,
            receipts,
            header.OrderScope,
            header.Country,
            header.CurrencyCode,
            header.TotalFc,
            header.SubTotalFc,
            header.TaxTotalFc,
            expenses);
    }

    public async Task<IPagedList<PurchaseOrderListRow>> SearchAsync(
        PurchaseOrderSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var orders =
            from p in _dbContext.PurchaseOrders.AsNoTracking()
            join s in _dbContext.Suppliers on p.SupplierId equals s.Id
            select new { p, SupplierName = s.Name };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            orders = orders.Where(x =>
                x.p.PoNo.Contains(search)
                || x.SupplierName.Contains(search)
                || (x.p.Remarks != null && x.p.Remarks.Contains(search)));
        }

        if (Enum.TryParse<PurchaseOrderStatus>(query.Status, ignoreCase: true, out var status))
        {
            orders = orders.Where(x => x.p.Status == status);
        }

        if (query.SupplierId.HasValue)
        {
            orders = orders.Where(x => x.p.SupplierId == query.SupplierId.Value);
        }

        orders = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("pono", "asc") => orders.OrderBy(x => x.p.PoNo),
            ("pono", _) => orders.OrderByDescending(x => x.p.PoNo),
            ("supplier", "asc") => orders.OrderBy(x => x.SupplierName).ThenBy(x => x.p.PoNo),
            ("supplier", _) => orders.OrderByDescending(x => x.SupplierName).ThenBy(x => x.p.PoNo),
            ("status", "asc") => orders.OrderBy(x => x.p.Status).ThenBy(x => x.p.OrderDate),
            ("status", _) => orders.OrderByDescending(x => x.p.Status).ThenByDescending(x => x.p.OrderDate),
            ("total", "asc") => orders.OrderBy(x => x.p.Total).ThenBy(x => x.p.PoNo),
            ("total", _) => orders.OrderByDescending(x => x.p.Total).ThenBy(x => x.p.PoNo),
            ("orderdate", "asc") => orders.OrderBy(x => x.p.OrderDate).ThenBy(x => x.p.Id),
            _ => orders.OrderByDescending(x => x.p.OrderDate).ThenByDescending(x => x.p.Id)
        };

        var page = await orders
            .Select(x => new
            {
                x.p.Id,
                x.p.PoNo,
                x.p.OrderDate,
                x.SupplierName,
                x.p.Status,
                x.p.Total,
                x.p.Remarks,
                x.p.OrderScope,
                x.p.CurrencyCode,
                x.p.TotalFc,
                LineCount = _dbContext.PurchaseOrderLines.Count(l => l.PoId == x.p.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new PurchaseOrderListRow(
                x.Id,
                x.PoNo,
                x.OrderDate,
                x.SupplierName,
                x.Status.DisplayName(),
                x.Total,
                x.LineCount,
                x.Remarks,
                x.OrderScope.DisplayName(),
                x.CurrencyCode,
                x.TotalFc))
            .ToList();

        return PagedList<PurchaseOrderListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public async Task<IReadOnlyList<PurchaseItemOption>> GetItemOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive && i.ItemType != ItemType.Finished)
            .OrderBy(i => i.Code)
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                i.BaseUomId,
                BaseUomName = i.BaseUom != null ? i.BaseUom.Name : string.Empty,
                i.PurchaseUomId
            })
            .ToListAsync(cancellationToken);

        var itemIds = items.Select(i => i.Id).ToArray();

        var conversions = await (
                from c in _dbContext.ItemUoms.AsNoTracking()
                join u in _dbContext.UnitsOfMeasure on c.UomId equals u.Id
                where itemIds.Contains(c.ItemId)
                select new { c.ItemId, u.Id, u.Name, c.FactorToBase })
            .ToListAsync(cancellationToken);

        return items
            .Select(item =>
            {
                var uoms = new List<PurchaseItemUomOption>
                {
                    new(item.BaseUomId, item.BaseUomName, 1m)
                };

                uoms.AddRange(conversions
                    .Where(c => c.ItemId == item.Id && c.Id != item.BaseUomId)
                    .OrderBy(c => c.FactorToBase)
                    .Select(c => new PurchaseItemUomOption(c.Id, c.Name, c.FactorToBase)));

                var defaultUomId = item.PurchaseUomId.HasValue
                                   && uoms.Any(u => u.Id == item.PurchaseUomId.Value)
                    ? item.PurchaseUomId.Value
                    : item.BaseUomId;

                return new PurchaseItemOption(
                    item.Id,
                    item.Code,
                    item.Name,
                    item.BaseUomId,
                    item.BaseUomName,
                    defaultUomId,
                    uoms);
            })
            .ToList();
    }

    public async Task<IReadOnlyDictionary<int, decimal>> GetLastPurchasePricesAsync(
        int supplierId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.GoodsReceiptLines
            .AsNoTracking()
            .Where(l => l.Grn != null
                        && l.Grn.SupplierId == supplierId
                        && l.Grn.Status == GoodsReceiptStatus.Posted)
            .OrderByDescending(l => l.Grn!.ReceiptDate)
            .ThenByDescending(l => l.Id)
            .Select(l => new { l.ItemId, l.UnitCostBase })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.ItemId)
            .ToDictionary(group => group.Key, group => group.First().UnitCostBase);
    }

    private async Task<List<BuiltLine>> BuildLinesAsync(
        IReadOnlyList<PurchaseOrderLineInput> lines,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            throw new BusinessException("Add at least one item to the purchase order.");
        }

        if (lines.Count > MaxLines)
        {
            throw new BusinessException($"A maximum of {MaxLines} purchase order lines can be saved at once.");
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
            throw new BusinessException("Each item can appear only once on a purchase order.");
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
            throw new BusinessException("An inactive item cannot be ordered.");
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

            var isBaseCurrency = string.Equals(currencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase);
            var unitPriceFc = line.UnitPrice;
            var lineTotalFc = decimal.Round(line.Qty * unitPriceFc, 2);
            var taxAmountFc = decimal.Round(lineTotalFc * line.TaxPercent / 100m, 2);

            var unitPricePkr = isBaseCurrency ? unitPriceFc : (line.UnitPricePkr ?? 0m);
            var lineTotalPkr = isBaseCurrency ? lineTotalFc : decimal.Round(line.Qty * unitPricePkr, 2);
            var taxAmountPkr = isBaseCurrency ? taxAmountFc : decimal.Round(lineTotalPkr * line.TaxPercent / 100m, 2);

            built.Add(new BuiltLine(
                line.ItemId,
                line.UomId,
                line.Qty,
                decimal.Round(line.Qty * factor, 4),
                unitPricePkr,
                unitPriceFc,
                line.TaxPercent,
                lineTotalPkr,
                lineTotalFc,
                taxAmountPkr,
                taxAmountFc,
                line.UnitPricePkr.HasValue));
        }

        return built;
    }

    private async Task EnsureActiveSupplierAsync(int supplierId, CancellationToken cancellationToken)
    {
        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == supplierId, cancellationToken);

        if (supplier is null)
        {
            throw new BusinessException("The supplier was not found.");
        }

        if (!supplier.IsActive)
        {
            throw new BusinessException("An inactive supplier cannot be used on a new purchase order.");
        }
    }

    private static void ValidateDates(DateTime orderDate, DateTime? expectedDate)
    {
        if (orderDate == default)
        {
            throw new BusinessException("Enter the order date.");
        }

        if (expectedDate.HasValue && expectedDate.Value.Date < orderDate.Date)
        {
            throw new BusinessException("The expected date cannot be before the order date.");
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
        PurchaseOrder order,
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

    private static void AddLines(PurchaseOrder order, IReadOnlyList<BuiltLine> lines)
    {
        foreach (var line in lines)
        {
            order.Lines.Add(new PurchaseOrderLine
            {
                ItemId = line.ItemId,
                UomId = line.UomId,
                Qty = line.Qty,
                QtyBase = line.QtyBase,
                UnitPrice = line.UnitPricePkr,
                UnitPriceFc = line.UnitPriceFc,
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

    private sealed record BuiltLine(
        int ItemId,
        int UomId,
        decimal Qty,
        decimal QtyBase,
        decimal UnitPricePkr,
        decimal UnitPriceFc,
        decimal TaxPercent,
        decimal LineTotalPkr,
        decimal LineTotalFc,
        decimal TaxAmountPkr,
        decimal TaxAmountFc,
        bool HasExplicitPkr);
}
