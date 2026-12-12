using IMS.Core.Constants;
using IMS.Core.Domain.Purchase;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Purchase;

/// <summary>
/// One purchase order line submitted when receiving goods. Lines with <see cref="Qty"/> &lt;= 0 are skipped
/// so a partial delivery (for example 2 out of 4 rows on a PO) leaves the remaining rows pending.
/// </summary>
public sealed record PoReceiptLineInput(
    int PoLineId,
    decimal Qty,
    decimal? UnitPrice = null);

public sealed record GrnExpenseInput(
    int ExpenseTypeId,
    decimal Amount,
    string? PartyName = null,
    string? BillNo = null,
    string? Remarks = null,
    bool AddToSupplierPayment = false);

public sealed record GoodsReceiptExpenseDetails(
    int Id,
    int ExpenseTypeId,
    string ExpenseType,
    string? PartyName,
    string? BillNo,
    decimal Amount,
    string? Remarks,
    bool AddToSupplierPayment = false);

public sealed record GoodsReceiptResult(
    int Id,
    string GrnNo,
    PurchaseOrderStatus? PoStatus);

public sealed record ReceivablePurchaseOrderOption(
    int Id,
    string PoNo,
    string Supplier,
    DateTime OrderDate,
    PurchaseOrderStatus Status,
    int PendingLineCount,
    int TotalLineCount);

public sealed record PoReceivePreparationLine(
    int PoLineId,
    int ItemId,
    string Code,
    string Name,
    int UomId,
    string Uom,
    string BaseUom,
    decimal FactorToBase,
    decimal OrderedQty,
    decimal OrderedQtyBase,
    decimal ReceivedQtyBase,
    decimal PendingQtyBase,
    decimal UnitPrice,
    decimal TaxPercent)
{
    public decimal ReceivedQty => FactorToBase > 0m ? decimal.Round(ReceivedQtyBase / FactorToBase, 4) : ReceivedQtyBase;

    public decimal PendingQty => FactorToBase > 0m ? decimal.Round(PendingQtyBase / FactorToBase, 4) : PendingQtyBase;

    public bool IsFullyReceived => PendingQtyBase <= 0m;

    public string LineStatus =>
        ReceivedQtyBase <= 0m
            ? "Pending"
            : PendingQtyBase <= 0m
                ? "Received"
                : "Partial";
}

public sealed record PoReceivePreparation(
    int PoId,
    string PoNo,
    int SupplierId,
    string Supplier,
    DateTime OrderDate,
    PurchaseOrderStatus Status,
    decimal TolerancePercent,
    IReadOnlyList<PoReceivePreparationLine> Lines,
    TradeScope OrderScope = TradeScope.National,
    string Country = "Pakistan",
    string CurrencyCode = "PKR",
    decimal PoTotal = 0m,
    decimal PoTotalFc = 0m);

public sealed record GoodsReceiptLineDetails(
    int Id,
    int? PoLineId,
    int ItemId,
    string Code,
    string Name,
    string Uom,
    string BaseUom,
    decimal Qty,
    decimal QtyBase,
    decimal UnitPrice,
    decimal UnitCostBase,
    decimal LandedUnitCost,
    decimal TaxPercent,
    decimal LineTotal);

public sealed record GoodsReceiptDetails(
    int Id,
    string GrnNo,
    int? PoId,
    string? PoNo,
    int SupplierId,
    string Supplier,
    int WarehouseId,
    string Warehouse,
    DateTime ReceiptDate,
    string? SupplierInvoiceNo,
    decimal OtherCharges,
    decimal SubTotal,
    decimal TaxTotal,
    decimal Total,
    decimal PaidAmount,
    GoodsReceiptStatus Status,
    string? Remarks,
    DateTime? PostedAtUtc,
    IReadOnlyList<GoodsReceiptLineDetails> Lines,
    TradeScope OrderScope = TradeScope.National,
    string Country = "Pakistan",
    string CurrencyCode = "PKR",
    decimal TotalFc = 0m,
    IReadOnlyList<GoodsReceiptExpenseDetails> Expenses = null!)
{
    public IReadOnlyList<GoodsReceiptExpenseDetails> ExpenseList =>
        Expenses ?? Array.Empty<GoodsReceiptExpenseDetails>();
}

public sealed record GoodsReceiptListRow(
    int Id,
    string GrnNo,
    DateTime Date,
    string? PoNo,
    string Supplier,
    string Warehouse,
    string Status,
    decimal Total,
    int LineCount);

public sealed class GoodsReceiptSearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int? SupplierId { get; set; }

    public int? WarehouseId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IGoodsReceiptService
{
    Task<IReadOnlyList<ReceivablePurchaseOrderOption>> GetReceivableOrdersAsync(
        CancellationToken cancellationToken = default);

    Task<PoReceivePreparation?> GetPoReceivePreparationAsync(
        int poId,
        CancellationToken cancellationToken = default);

    Task<GoodsReceiptResult> PostFromPoAsync(
        int poId,
        int warehouseId,
        DateTime receiptDate,
        string? supplierInvoiceNo,
        decimal otherCharges,
        string? remarks,
        IReadOnlyList<PoReceiptLineInput> lines,
        CancellationToken cancellationToken = default,
        decimal? goodsTotalPkr = null,
        IReadOnlyList<GrnExpenseInput>? expenses = null);

    /// <summary>
    /// Receives the whole pending quantity of a single purchase order line, posting stock immediately.
    /// Used by the per-row "Received" button so one item can be booked without touching the other rows.
    /// </summary>
    Task<GoodsReceiptResult> ReceivePendingLineAsync(
        int poId,
        int poLineId,
        int warehouseId,
        CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task<GoodsReceiptDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<GoodsReceiptListRow>> SearchAsync(
        GoodsReceiptSearchQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Goods receipt notes (plan §8.4): receives full or partial lines against an approved purchase order,
/// allocates freight/other charges to landed unit cost, posts stock IN through <see cref="IStockService"/>,
/// and transitions the purchase order between <see cref="PurchaseOrderStatus.PartiallyReceived"/> and
/// <see cref="PurchaseOrderStatus.Received"/>.
/// </summary>
public class GoodsReceiptService : IGoodsReceiptService
{
    private readonly AppDbContext _dbContext;
    private readonly IStockService _stockService;
    private readonly IDocumentSequenceService _documentSequence;
    private readonly ISettingService _settingService;

    public GoodsReceiptService(
        AppDbContext dbContext,
        IStockService stockService,
        IDocumentSequenceService documentSequence,
        ISettingService settingService)
    {
        _dbContext = dbContext;
        _stockService = stockService;
        _documentSequence = documentSequence;
        _settingService = settingService;
    }

    public async Task<IReadOnlyList<ReceivablePurchaseOrderOption>> GetReceivableOrdersAsync(
        CancellationToken cancellationToken = default)
    {
        var orders = await (
                from p in _dbContext.PurchaseOrders.AsNoTracking()
                join s in _dbContext.Suppliers.AsNoTracking() on p.SupplierId equals s.Id
                where p.Status == PurchaseOrderStatus.Approved
                      || p.Status == PurchaseOrderStatus.PartiallyReceived
                orderby p.OrderDate descending, p.Id descending
                select new
                {
                    p.Id,
                    p.PoNo,
                    SupplierName = s.Name,
                    p.OrderDate,
                    p.Status,
                    TotalLineCount = _dbContext.PurchaseOrderLines.Count(l => l.PoId == p.Id),
                    PendingLineCount = _dbContext.PurchaseOrderLines.Count(l => l.PoId == p.Id && l.ReceivedQtyBase < l.QtyBase)
                })
            .ToListAsync(cancellationToken);

        return orders
            .Select(o => new ReceivablePurchaseOrderOption(
                o.Id,
                o.PoNo,
                o.SupplierName,
                o.OrderDate,
                o.Status,
                o.PendingLineCount,
                o.TotalLineCount))
            .ToList();
    }

    public async Task<PoReceivePreparation?> GetPoReceivePreparationAsync(
        int poId,
        CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.PurchaseOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == poId, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var supplierName = await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == header.SupplierId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var lineData = await _dbContext.PurchaseOrderLines
            .AsNoTracking()
            .Where(l => l.PoId == poId)
            .OrderBy(l => l.Id)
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

        var tolerance = Math.Max(
            0m,
            await _settingService.GetDecimalAsync(SettingNames.OverReceiptTolerancePercent, 5m));

        var lines = lineData
            .Select(l =>
            {
                items.TryGetValue(l.ItemId, out var item);
                var baseUomName = item is not null
                    ? uoms.GetValueOrDefault(item.BaseUomId, string.Empty)
                    : string.Empty;
                var factor = l.Qty > 0m ? decimal.Round(l.QtyBase / l.Qty, 6) : 1m;
                var pendingBase = Math.Max(0m, l.QtyBase - l.ReceivedQtyBase);

                return new PoReceivePreparationLine(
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
                    l.ReceivedQtyBase,
                    pendingBase,
                    l.UnitPrice,
                    l.TaxPercent);
            })
            .ToList();

        return new PoReceivePreparation(
            header.Id,
            header.PoNo,
            header.SupplierId,
            supplierName,
            header.OrderDate,
            header.Status,
            tolerance,
            lines,
            header.OrderScope,
            header.Country,
            header.CurrencyCode,
            header.Total,
            header.TotalFc);
    }

    public async Task<GoodsReceiptResult> ReceivePendingLineAsync(
        int poId,
        int poLineId,
        int warehouseId,
        CancellationToken cancellationToken = default)
    {
        if (warehouseId <= 0)
        {
            throw new BusinessException("Select a destination warehouse.");
        }

        var order = await _dbContext.PurchaseOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == poId, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The purchase order was not found.");
        }

        if (order.Status is not (PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived))
        {
            throw new BusinessException(
                "Goods can only be received against an approved or partially received purchase order.");
        }

        var line = await _dbContext.PurchaseOrderLines
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == poLineId && l.PoId == poId, cancellationToken);

        if (line is null)
        {
            throw new BusinessException("The purchase order line was not found.");
        }

        var pendingBase = decimal.Round(line.QtyBase - line.ReceivedQtyBase, 4);

        if (pendingBase <= 0m)
        {
            throw new BusinessException("This item has already been fully received.");
        }

        // Send the pending quantity in the ordered UoM; PostFromPoAsync converts it back to base units
        // with the same factor, so the whole remaining balance is received in one go.
        var factor = line.Qty > 0m ? line.QtyBase / line.Qty : 1m;
        var pendingQty = factor > 0m ? pendingBase / factor : pendingBase;
        var receiptDate = DateTime.Today < order.OrderDate.Date ? order.OrderDate.Date : DateTime.Today;

        return await PostFromPoAsync(
            poId,
            warehouseId,
            receiptDate,
            supplierInvoiceNo: null,
            otherCharges: 0m,
            remarks: null,
            new[] { new PoReceiptLineInput(poLineId, pendingQty, line.UnitPrice) },
            cancellationToken);
    }

    public async Task<GoodsReceiptResult> PostFromPoAsync(
        int poId,
        int warehouseId,
        DateTime receiptDate,
        string? supplierInvoiceNo,
        decimal otherCharges,
        string? remarks,
        IReadOnlyList<PoReceiptLineInput> lines,
        CancellationToken cancellationToken = default,
        decimal? goodsTotalPkr = null,
        IReadOnlyList<GrnExpenseInput>? expenses = null)
    {
        if (receiptDate == default)
        {
            throw new BusinessException("Enter the receipt date.");
        }

        var activeExpenses = (expenses ?? Array.Empty<GrnExpenseInput>())
            .Where(e => e.Amount > 0m)
            .ToList();

        if (expenses is not null && expenses.Any(e => e.Amount < 0m))
        {
            throw new BusinessException("Expense amount cannot be negative.");
        }

        var effectiveOtherCharges = activeExpenses.Count > 0
            ? decimal.Round(activeExpenses.Sum(e => e.Amount), 2)
            : otherCharges;

        if (effectiveOtherCharges < 0m)
        {
            throw new BusinessException("Other charges cannot be negative.");
        }

        EntryLimits.Amount(effectiveOtherCharges, "Other charges");

        if (activeExpenses.Count > 0)
        {
            var expenseTypeIds = activeExpenses.Select(e => e.ExpenseTypeId).Distinct().ToArray();
            var existingCount = await _dbContext.ExpenseTypes
                .CountAsync(t => expenseTypeIds.Contains(t.Id), cancellationToken);
            if (existingCount != expenseTypeIds.Length)
            {
                throw new BusinessException("One or more selected expense types were not found.");
            }
        }

        if (lines is null || lines.Count == 0)
        {
            throw new BusinessException("Enter a received quantity for at least one purchase order line.");
        }

        if (lines.Any(l => l.Qty < 0m))
        {
            throw new BusinessException("Received quantity cannot be negative.");
        }

        EntryLimits.Qty(lines.Max(l => l.Qty), "Received quantity");

        var activeInputs = lines.Where(l => l.Qty > 0m).ToList();

        if (activeInputs.Count == 0)
        {
            throw new BusinessException("Enter a received quantity greater than zero for at least one line.");
        }

        if (activeInputs.GroupBy(l => l.PoLineId).Any(g => g.Count() > 1))
        {
            throw new BusinessException("Each purchase order line can appear only once on a goods receipt.");
        }

        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == warehouseId, cancellationToken))
        {
            throw new BusinessException("Select a valid destination warehouse.");
        }

        var tolerancePercent = Math.Max(
            0m,
            await _settingService.GetDecimalAsync(SettingNames.OverReceiptTolerancePercent, 5m));

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var order = await _dbContext.PurchaseOrders
                .Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.Id == poId, cancellationToken);

            if (order is null)
            {
                throw new BusinessException("The purchase order was not found.");
            }

            if (order.Status is not (PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived))
            {
                throw new BusinessException(
                    "Goods can only be received against an approved or partially received purchase order.");
            }

            if (receiptDate.Date < order.OrderDate.Date)
            {
                throw new BusinessException("The receipt date cannot be before the purchase order date.");
            }

            var poLinesById = order.Lines.ToDictionary(l => l.Id);
            var itemIds = order.Lines.Select(l => l.ItemId).Distinct().ToArray();

            var itemCodes = await _dbContext.Items
                .AsNoTracking()
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);

            var staged = new List<StagedReceiptLine>(activeInputs.Count);

            foreach (var input in activeInputs)
            {
                if (!poLinesById.TryGetValue(input.PoLineId, out var poLine))
                {
                    throw new BusinessException(
                        "One or more lines do not belong to the selected purchase order.");
                }

                var code = itemCodes.GetValueOrDefault(poLine.ItemId, poLine.ItemId.ToString());

                if (poLine.ReceivedQtyBase >= poLine.QtyBase)
                {
                    throw new BusinessException(
                        $"Item '{code}' has already been fully received on this purchase order.");
                }

                var unitPrice = input.UnitPrice ?? poLine.UnitPrice;
                if (unitPrice < 0m)
                {
                    throw new BusinessException("Unit price cannot be negative.");
                }

                EntryLimits.UnitPrice(unitPrice);

                var factor = poLine.Qty > 0m ? poLine.QtyBase / poLine.Qty : 1m;
                var qtyBase = decimal.Round(input.Qty * factor, 4);

                if (qtyBase <= 0m)
                {
                    throw new BusinessException($"Received quantity for item '{code}' is too small.");
                }

                var maxAllowedBase = decimal.Round(poLine.QtyBase * (1m + (tolerancePercent / 100m)), 4);

                if (poLine.ReceivedQtyBase + qtyBase > maxAllowedBase)
                {
                    var remainingMaxInUom = factor > 0m
                        ? decimal.Round((maxAllowedBase - poLine.ReceivedQtyBase) / factor, 4)
                        : maxAllowedBase - poLine.ReceivedQtyBase;

                    throw new BusinessException(
                        $"Received quantity for item '{code}' exceeds the allowed pending quantity " +
                        $"(max {remainingMaxInUom:0.####} with {tolerancePercent:0.##}% tolerance).");
                }

                var lineTotal = decimal.Round(input.Qty * unitPrice, 2);
                var taxAmount = decimal.Round(lineTotal * poLine.TaxPercent / 100m, 2);
                var unitCostBase = decimal.Round((input.Qty * unitPrice) / qtyBase, 4);

                staged.Add(new StagedReceiptLine(
                    poLine,
                    input.Qty,
                    qtyBase,
                    unitPrice,
                    unitCostBase,
                    poLine.TaxPercent,
                    lineTotal,
                    taxAmount));
            }

            var totalLineValueFc = staged.Sum(s => s.LineTotal);
            var totalQtyBase = staged.Sum(s => s.QtyBase);
            var roundedOtherCharges = decimal.Round(effectiveOtherCharges, 4);

            var grnNo = await _documentSequence.NextAsync(
                DocumentTypes.GoodsReceipt,
                DocumentTypes.GoodsReceipt,
                receiptDate,
                cancellationToken);

            var subTotalFc = staged.Sum(s => s.LineTotal);
            var taxTotalFc = staged.Sum(s => s.TaxAmount);
            var totalFc = subTotalFc + taxTotalFc;

            var isForeign = !string.Equals(order.CurrencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase);

            decimal goodsPkr;
            decimal subTotalPkr;
            decimal taxTotalPkr;

            if (!isForeign)
            {
                subTotalPkr = subTotalFc;
                taxTotalPkr = taxTotalFc;
                goodsPkr = totalFc;
            }
            else
            {
                if (goodsTotalPkr.HasValue && goodsTotalPkr.Value > 0m)
                {
                    goodsPkr = decimal.Round(goodsTotalPkr.Value, 2);
                }
                else if (order.TotalFc > 0m)
                {
                    goodsPkr = decimal.Round(order.Total * (totalFc / order.TotalFc), 2);
                }
                else
                {
                    throw new BusinessException(
                        $"Enter the goods value in {CurrencyCatalog.BaseCurrency} for an international receipt.");
                }

                EntryLimits.Total(goodsPkr, "The PKR goods value");
                taxTotalPkr = totalFc > 0m ? decimal.Round(goodsPkr * (taxTotalFc / totalFc), 2) : 0m;
                subTotalPkr = goodsPkr - taxTotalPkr;
            }

            var grn = new GoodsReceipt
            {
                GrnNo = grnNo,
                PoId = order.Id,
                SupplierId = order.SupplierId,
                WarehouseId = warehouseId,
                ReceiptDate = receiptDate.Date,
                SupplierInvoiceNo = Trim(supplierInvoiceNo, 50),
                OtherCharges = roundedOtherCharges,
                SubTotal = subTotalPkr,
                TaxTotal = taxTotalPkr,
                Total = goodsPkr + decimal.Round(roundedOtherCharges, 2),
                TotalFc = totalFc,
                OrderScope = order.OrderScope,
                Country = order.Country,
                CurrencyCode = order.CurrencyCode,
                Status = GoodsReceiptStatus.Posted,
                Remarks = Trim(remarks, 500),
                PostedAtUtc = DateTime.UtcNow
            };

            foreach (var exp in activeExpenses)
            {
                grn.Expenses.Add(new GoodsReceiptExpense
                {
                    ExpenseTypeId = exp.ExpenseTypeId,
                    PartyName = Trim(exp.PartyName, 150),
                    BillNo = Trim(exp.BillNo, 50),
                    Amount = decimal.Round(exp.Amount, 2),
                    AddToSupplierPayment = exp.AddToSupplierPayment,
                    Remarks = Trim(exp.Remarks, 300)
                });
            }

            var supplierExpenseAdded = decimal.Round(
                activeExpenses.Where(e => e.AddToSupplierPayment).Sum(e => decimal.Round(e.Amount, 2)),
                2);

            if (supplierExpenseAdded > 0m)
            {
                var poPayment = await _dbContext.PurchaseOrderPayments
                    .FirstOrDefaultAsync(p => p.PoId == order.Id, cancellationToken);

                if (poPayment is not null && poPayment.Status != SupplierPaymentStatus.Cancelled)
                {
                    poPayment.SupplierExpenseAmount = decimal.Round(poPayment.SupplierExpenseAmount + supplierExpenseAdded, 2);
                    poPayment.TotalAmount = decimal.Round(poPayment.OrderAmount + poPayment.SupplierExpenseAmount, 2);
                    poPayment.Status = SupplierPaymentService.ComputeStatus(poPayment.TotalAmount, poPayment.PaidAmount);
                }
            }

            foreach (var s in staged)
            {
                var lineValuePkr = !isForeign
                    ? s.LineTotal
                    : totalLineValueFc > 0m
                        ? decimal.Round(subTotalPkr * (s.LineTotal / totalLineValueFc), 2)
                        : decimal.Round(subTotalPkr * (s.QtyBase / totalQtyBase), 2);

                var unitCostBasePkr = decimal.Round(lineValuePkr / s.QtyBase, 4);

                decimal landedUnitCost;
                if (roundedOtherCharges > 0m)
                {
                    var share = totalLineValueFc > 0m
                        ? roundedOtherCharges * (s.LineTotal / totalLineValueFc)
                        : roundedOtherCharges * (s.QtyBase / totalQtyBase);

                    landedUnitCost = decimal.Round(unitCostBasePkr + (share / s.QtyBase), 4);
                }
                else
                {
                    landedUnitCost = unitCostBasePkr;
                }

                grn.Lines.Add(new GoodsReceiptLine
                {
                    PoLineId = s.PoLine.Id,
                    ItemId = s.PoLine.ItemId,
                    UomId = s.PoLine.UomId,
                    Qty = s.Qty,
                    QtyBase = s.QtyBase,
                    UnitPrice = s.UnitPrice,
                    UnitCostBase = unitCostBasePkr,
                    LandedUnitCost = landedUnitCost,
                    TaxPercent = s.TaxPercent,
                    LineTotal = s.LineTotal
                });
            }

            _dbContext.GoodsReceipts.Add(grn);
            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var grnLine in grn.Lines)
            {
                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = grnLine.ItemId,
                        WarehouseId = warehouseId,
                        Type = MovementType.PurchaseReceipt,
                        QtyBase = grnLine.QtyBase,
                        UnitCost = grnLine.LandedUnitCost,
                        Date = receiptDate.Date,
                        ReferenceType = DocumentTypes.GoodsReceipt,
                        ReferenceId = grn.Id,
                        ReferenceNo = grnNo,
                        Remarks = $"Against {order.PoNo}"
                    },
                    cancellationToken);

                var poLine = poLinesById[grnLine.PoLineId!.Value];
                poLine.ReceivedQtyBase = decimal.Round(poLine.ReceivedQtyBase + grnLine.QtyBase, 4);
            }

            order.Status = order.Lines.All(l => l.ReceivedQtyBase >= l.QtyBase)
                ? PurchaseOrderStatus.Received
                : PurchaseOrderStatus.PartiallyReceived;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new GoodsReceiptResult(grn.Id, grnNo, order.Status);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Stock or order quantities were changed by another user. Reload the page and try again.");
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The goods receipt number was taken by another user. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task CancelAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var grn = await _dbContext.GoodsReceipts
                .Include(g => g.Lines)
                .Include(g => g.Expenses)
                .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

            if (grn is null)
            {
                throw new BusinessException("The goods receipt was not found.");
            }

            if (grn.Status != GoodsReceiptStatus.Posted)
            {
                throw new BusinessException("Only a posted goods receipt can be cancelled.");
            }

            if (grn.PaidAmount > 0m)
            {
                throw new BusinessException(
                    "This goods receipt has supplier payments allocated to it and cannot be cancelled.");
            }

            PurchaseOrder? order = null;
            Dictionary<int, PurchaseOrderLine>? poLinesById = null;

            if (grn.PoId.HasValue)
            {
                order = await _dbContext.PurchaseOrders
                    .Include(p => p.Lines)
                    .FirstOrDefaultAsync(p => p.Id == grn.PoId.Value, cancellationToken);

                poLinesById = order?.Lines.ToDictionary(l => l.Id);
            }

            foreach (var line in grn.Lines)
            {
                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = grn.WarehouseId,
                        Type = MovementType.PurchaseReturn,
                        QtyBase = -line.QtyBase,
                        Date = DateTime.Today,
                        ReferenceType = DocumentTypes.GoodsReceipt,
                        ReferenceId = grn.Id,
                        ReferenceNo = grn.GrnNo,
                        Remarks = $"Cancellation of {grn.GrnNo}"
                    },
                    cancellationToken);

                if (line.PoLineId.HasValue
                    && poLinesById is not null
                    && poLinesById.TryGetValue(line.PoLineId.Value, out var poLine))
                {
                    poLine.ReceivedQtyBase = Math.Max(0m, decimal.Round(poLine.ReceivedQtyBase - line.QtyBase, 4));
                }
            }

            if (order is not null && order.Status != PurchaseOrderStatus.Cancelled)
            {
                if (order.Lines.All(l => l.ReceivedQtyBase <= 0m))
                {
                    order.Status = PurchaseOrderStatus.Approved;
                }
                else if (order.Lines.All(l => l.ReceivedQtyBase >= l.QtyBase))
                {
                    order.Status = PurchaseOrderStatus.Received;
                }
                else
                {
                    order.Status = PurchaseOrderStatus.PartiallyReceived;
                }
            }

            grn.Status = GoodsReceiptStatus.Cancelled;

            if (grn.PoId.HasValue)
            {
                var supplierExpenseRemoved = decimal.Round(
                    grn.Expenses.Where(e => e.AddToSupplierPayment).Sum(e => e.Amount),
                    2);

                if (supplierExpenseRemoved > 0m)
                {
                    var poPayment = await _dbContext.PurchaseOrderPayments
                        .FirstOrDefaultAsync(p => p.PoId == grn.PoId.Value, cancellationToken);

                    if (poPayment is not null && poPayment.Status != SupplierPaymentStatus.Cancelled)
                    {
                        var newExpenseAmount = Math.Max(0m, decimal.Round(poPayment.SupplierExpenseAmount - supplierExpenseRemoved, 2));
                        var newTotalAmount = decimal.Round(poPayment.OrderAmount + newExpenseAmount, 2);

                        if (poPayment.PaidAmount > newTotalAmount)
                        {
                            throw new BusinessException(
                                "Cannot reverse supplier-side expenses on this receipt because payments already exceed the remaining PO payable.");
                        }

                        poPayment.SupplierExpenseAmount = newExpenseAmount;
                        poPayment.TotalAmount = newTotalAmount;
                        poPayment.Status = SupplierPaymentService.ComputeStatus(poPayment.TotalAmount, poPayment.PaidAmount);
                    }
                }
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Stock was changed by another user while cancelling the goods receipt. Try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<GoodsReceiptDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.GoodsReceipts
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == header.SupplierId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == header.WarehouseId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        string? poNo = null;
        if (header.PoId.HasValue)
        {
            poNo = await _dbContext.PurchaseOrders
                .AsNoTracking()
                .Where(p => p.Id == header.PoId.Value)
                .Select(p => p.PoNo)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var lineData = await _dbContext.GoodsReceiptLines
            .AsNoTracking()
            .Where(l => l.GrnId == id)
            .OrderBy(l => l.Id)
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

                return new GoodsReceiptLineDetails(
                    l.Id,
                    l.PoLineId,
                    l.ItemId,
                    item?.Code ?? string.Empty,
                    item?.Name ?? string.Empty,
                    uoms.GetValueOrDefault(l.UomId, string.Empty),
                    baseUomName,
                    l.Qty,
                    l.QtyBase,
                    l.UnitPrice,
                    l.UnitCostBase,
                    l.LandedUnitCost,
                    l.TaxPercent,
                    l.LineTotal);
            })
            .ToList();

        var expenses = await (
                from e in _dbContext.GoodsReceiptExpenses.AsNoTracking()
                join t in _dbContext.ExpenseTypes.AsNoTracking() on e.ExpenseTypeId equals t.Id
                where e.GrnId == id
                orderby e.Id
                select new GoodsReceiptExpenseDetails(
                    e.Id,
                    e.ExpenseTypeId,
                    t.Name,
                    e.PartyName,
                    e.BillNo,
                    e.Amount,
                    e.Remarks,
                    e.AddToSupplierPayment))
            .ToListAsync(cancellationToken);

        return new GoodsReceiptDetails(
            header.Id,
            header.GrnNo,
            header.PoId,
            poNo,
            header.SupplierId,
            supplier,
            header.WarehouseId,
            warehouse,
            header.ReceiptDate,
            header.SupplierInvoiceNo,
            header.OtherCharges,
            header.SubTotal,
            header.TaxTotal,
            header.Total,
            header.PaidAmount,
            header.Status,
            header.Remarks,
            header.PostedAtUtc,
            lines,
            header.OrderScope,
            header.Country,
            header.CurrencyCode,
            header.TotalFc,
            expenses);
    }

    public async Task<IPagedList<GoodsReceiptListRow>> SearchAsync(
        GoodsReceiptSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var receipts =
            from g in _dbContext.GoodsReceipts.AsNoTracking()
            join s in _dbContext.Suppliers.AsNoTracking() on g.SupplierId equals s.Id
            join w in _dbContext.Warehouses.AsNoTracking() on g.WarehouseId equals w.Id
            join p in _dbContext.PurchaseOrders.AsNoTracking() on g.PoId equals p.Id into poJoin
            from po in poJoin.DefaultIfEmpty()
            select new
            {
                g,
                SupplierName = s.Name,
                WarehouseName = w.Name,
                PoNo = po != null ? po.PoNo : null
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            receipts = receipts.Where(x =>
                x.g.GrnNo.Contains(search)
                || x.SupplierName.Contains(search)
                || (x.PoNo != null && x.PoNo.Contains(search))
                || (x.g.SupplierInvoiceNo != null && x.g.SupplierInvoiceNo.Contains(search)));
        }

        if (Enum.TryParse<GoodsReceiptStatus>(query.Status, ignoreCase: true, out var status))
        {
            receipts = receipts.Where(x => x.g.Status == status);
        }

        if (query.SupplierId.HasValue)
        {
            receipts = receipts.Where(x => x.g.SupplierId == query.SupplierId.Value);
        }

        if (query.WarehouseId.HasValue)
        {
            receipts = receipts.Where(x => x.g.WarehouseId == query.WarehouseId.Value);
        }

        receipts = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("grnno", "asc") => receipts.OrderBy(x => x.g.GrnNo),
            ("grnno", _) => receipts.OrderByDescending(x => x.g.GrnNo),
            ("supplier", "asc") => receipts.OrderBy(x => x.SupplierName).ThenByDescending(x => x.g.Id),
            ("supplier", _) => receipts.OrderByDescending(x => x.SupplierName).ThenByDescending(x => x.g.Id),
            ("warehouse", "asc") => receipts.OrderBy(x => x.WarehouseName).ThenByDescending(x => x.g.Id),
            ("warehouse", _) => receipts.OrderByDescending(x => x.WarehouseName).ThenByDescending(x => x.g.Id),
            ("total", "asc") => receipts.OrderBy(x => x.g.Total).ThenByDescending(x => x.g.Id),
            ("total", _) => receipts.OrderByDescending(x => x.g.Total).ThenByDescending(x => x.g.Id),
            ("date", "asc") => receipts.OrderBy(x => x.g.ReceiptDate).ThenBy(x => x.g.Id),
            _ => receipts.OrderByDescending(x => x.g.ReceiptDate).ThenByDescending(x => x.g.Id)
        };

        var page = await receipts
            .Select(x => new
            {
                x.g.Id,
                x.g.GrnNo,
                x.g.ReceiptDate,
                x.PoNo,
                x.SupplierName,
                x.WarehouseName,
                x.g.Status,
                x.g.Total,
                LineCount = _dbContext.GoodsReceiptLines.Count(l => l.GrnId == x.g.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new GoodsReceiptListRow(
                x.Id,
                x.GrnNo,
                x.ReceiptDate,
                x.PoNo,
                x.SupplierName,
                x.WarehouseName,
                x.Status.DisplayName(),
                x.Total,
                x.LineCount))
            .ToList();

        return PagedList<GoodsReceiptListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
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

    private sealed record StagedReceiptLine(
        PurchaseOrderLine PoLine,
        decimal Qty,
        decimal QtyBase,
        decimal UnitPrice,
        decimal UnitCostBase,
        decimal TaxPercent,
        decimal LineTotal,
        decimal TaxAmount);
}
