using IMS.Core.Constants;
using IMS.Core.Domain.Sales;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Sales;

/// <summary>One sales order line submitted for delivery. Lines with <see cref="Qty"/> &lt;= 0 are skipped.</summary>
public sealed record DeliveryLineInput(int SoLineId, decimal Qty);

public sealed record DeliveryResult(int Id, string DeliveryNo, SalesOrderStatus SoStatus);

public sealed record DeliverableSalesOrderOption(
    int Id,
    string SoNo,
    string Customer,
    DateTime OrderDate,
    DateTime? DeliveryDate,
    SalesOrderStatus Status,
    int PendingLineCount,
    int TotalLineCount);

public sealed record SoDeliveryPreparationLine(
    int SoLineId,
    int ItemId,
    string Code,
    string Name,
    int UomId,
    string Uom,
    string BaseUom,
    decimal FactorToBase,
    decimal OrderedQty,
    decimal OrderedQtyBase,
    decimal DeliveredQtyBase,
    decimal PendingQtyBase,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal TaxPercent)
{
    public decimal DeliveredQty => FactorToBase > 0m
        ? decimal.Round(DeliveredQtyBase / FactorToBase, 4)
        : DeliveredQtyBase;

    public decimal PendingQty => FactorToBase > 0m
        ? decimal.Round(PendingQtyBase / FactorToBase, 4)
        : PendingQtyBase;

    public bool IsFullyDelivered => PendingQtyBase <= 0m;

    public string LineStatus =>
        DeliveredQtyBase <= 0m
            ? "Pending"
            : PendingQtyBase <= 0m
                ? "Delivered"
                : "Partial";
}

public sealed record SoDeliveryPreparation(
    int SoId,
    string SoNo,
    int CustomerId,
    string Customer,
    DateTime OrderDate,
    DateTime? DeliveryDate,
    SalesOrderStatus Status,
    int DefaultWarehouseId,
    IReadOnlyList<SoDeliveryPreparationLine> Lines);

public sealed record DeliveryLineDetails(
    int Id,
    int SoLineId,
    int ItemId,
    string Code,
    string Name,
    string Uom,
    string BaseUom,
    decimal Qty,
    decimal QtyBase,
    decimal UnitPrice,
    decimal DiscountPercent,
    decimal TaxPercent,
    decimal LineTotal,
    decimal CostAtSale,
    decimal LineCost);

public sealed record DeliveryDetails(
    int Id,
    string DeliveryNo,
    int SoId,
    string SoNo,
    int CustomerId,
    string Customer,
    int WarehouseId,
    string Warehouse,
    DateTime Date,
    StockDocumentStatus Status,
    string? VehicleNo,
    string? Remarks,
    DateTime? PostedAtUtc,
    int? InvoiceId,
    string? InvoiceNo,
    decimal SubTotal,
    decimal TaxTotal,
    decimal Total,
    IReadOnlyList<DeliveryLineDetails> Lines);

public sealed record DeliveryListRow(
    int Id,
    string DeliveryNo,
    DateTime Date,
    string SoNo,
    string Customer,
    string Warehouse,
    string Status,
    decimal Total,
    int LineCount);

public sealed class DeliverySearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int? CustomerId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IDeliveryService
{
    Task<IReadOnlyList<DeliverableSalesOrderOption>> GetDeliverableOrdersAsync(
        CancellationToken cancellationToken = default);

    Task<SoDeliveryPreparation?> GetPreparationAsync(
        int soId,
        CancellationToken cancellationToken = default);

    Task<DeliveryResult> PostFromSoAsync(
        int soId,
        int warehouseId,
        DateTime date,
        string? vehicleNo,
        string? remarks,
        IReadOnlyList<DeliveryLineInput> lines,
        CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task<DeliveryDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<DeliveryListRow>> SearchAsync(
        DeliverySearchQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Deliveries (plan §8.5): a confirmed order can go out in parts. Posting issues stock OUT through
/// <see cref="IStockService"/> (which blocks negative stock), stores the average cost at sale on
/// every line, and moves the order between PartiallyDelivered and Delivered.
/// </summary>
public class DeliveryService : IDeliveryService
{
    private readonly AppDbContext _dbContext;
    private readonly IStockService _stockService;
    private readonly IDocumentSequenceService _documentSequence;

    public DeliveryService(
        AppDbContext dbContext,
        IStockService stockService,
        IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _stockService = stockService;
        _documentSequence = documentSequence;
    }

    public async Task<IReadOnlyList<DeliverableSalesOrderOption>> GetDeliverableOrdersAsync(
        CancellationToken cancellationToken = default)
    {
        var orders = await (
                from s in _dbContext.SalesOrders.AsNoTracking()
                join c in _dbContext.Customers.AsNoTracking() on s.CustomerId equals c.Id
                where s.Status == SalesOrderStatus.Confirmed
                      || s.Status == SalesOrderStatus.PartiallyDelivered
                orderby s.OrderDate descending, s.Id descending
                select new
                {
                    s.Id,
                    s.SoNo,
                    CustomerName = c.Name,
                    s.OrderDate,
                    s.DeliveryDate,
                    s.Status,
                    TotalLineCount = _dbContext.SalesOrderLines.Count(l => l.SoId == s.Id),
                    PendingLineCount = _dbContext.SalesOrderLines
                        .Count(l => l.SoId == s.Id && l.DeliveredQtyBase < l.QtyBase)
                })
            .ToListAsync(cancellationToken);

        return orders
            .Select(o => new DeliverableSalesOrderOption(
                o.Id,
                o.SoNo,
                o.CustomerName,
                o.OrderDate,
                o.DeliveryDate,
                o.Status,
                o.PendingLineCount,
                o.TotalLineCount))
            .ToList();
    }

    public async Task<SoDeliveryPreparation?> GetPreparationAsync(
        int soId,
        CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.SalesOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == soId, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var customerName = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == header.CustomerId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var keyData = await _dbContext.SalesOrderLines
            .AsNoTracking()
            .Where(l => l.SoId == soId)
            .OrderBy(l => l.Id)
            .Select(l => new { l.Id, l.ItemId, l.UomId, l.Qty, l.QtyBase, l.DeliveredQtyBase, l.UnitPrice, l.DiscountPercent, l.TaxPercent })
            .ToListAsync(cancellationToken);

        var itemIds = keyData.Select(l => l.ItemId).Distinct().ToArray();

        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Code, i.Name, i.BaseUomId })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var uomIds = keyData.Select(l => l.UomId)
            .Concat(items.Values.Select(i => i.BaseUomId))
            .Distinct()
            .ToArray();

        var uoms = await _dbContext.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => uomIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);

        var lines = keyData
            .Select(l =>
            {
                items.TryGetValue(l.ItemId, out var item);
                var baseUomName = item is not null
                    ? uoms.GetValueOrDefault(item.BaseUomId, string.Empty)
                    : string.Empty;
                var factor = l.Qty > 0m ? decimal.Round(l.QtyBase / l.Qty, 6) : 1m;

                return new SoDeliveryPreparationLine(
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
                    l.DeliveredQtyBase,
                    Math.Max(0m, l.QtyBase - l.DeliveredQtyBase),
                    l.UnitPrice,
                    l.DiscountPercent,
                    l.TaxPercent);
            })
            .ToList();

        var defaultWarehouseId = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Type == WarehouseType.FinishedGoods)
            .OrderBy(w => w.Id)
            .Select(w => w.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return new SoDeliveryPreparation(
            header.Id,
            header.SoNo,
            header.CustomerId,
            customerName,
            header.OrderDate,
            header.DeliveryDate,
            header.Status,
            defaultWarehouseId,
            lines);
    }

    public async Task<DeliveryResult> PostFromSoAsync(
        int soId,
        int warehouseId,
        DateTime date,
        string? vehicleNo,
        string? remarks,
        IReadOnlyList<DeliveryLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        if (date == default)
        {
            throw new BusinessException("Enter the delivery date.");
        }

        if (lines is null || lines.Count == 0)
        {
            throw new BusinessException("Enter a delivery quantity for at least one sales order line.");
        }

        if (lines.Any(l => l.Qty < 0m))
        {
            throw new BusinessException("Delivery quantity cannot be negative.");
        }

        EntryLimits.Qty(lines.Max(l => l.Qty), "Delivery quantity");

        var activeInputs = lines.Where(l => l.Qty > 0m).ToList();

        if (activeInputs.Count == 0)
        {
            throw new BusinessException("Enter a delivery quantity greater than zero for at least one line.");
        }

        if (activeInputs.GroupBy(l => l.SoLineId).Any(g => g.Count() > 1))
        {
            throw new BusinessException("Each sales order line can appear only once on a delivery.");
        }

        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == warehouseId, cancellationToken))
        {
            throw new BusinessException("Select a valid warehouse.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var order = await _dbContext.SalesOrders
                .Include(s => s.Lines)
                .FirstOrDefaultAsync(s => s.Id == soId, cancellationToken);

            if (order is null)
            {
                throw new BusinessException("The sales order was not found.");
            }

            if (order.Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered))
            {
                throw new BusinessException(
                    "Only a confirmed or partially delivered sales order can be delivered.");
            }

            if (date.Date < order.OrderDate.Date)
            {
                throw new BusinessException("The delivery date cannot be before the sales order date.");
            }

            var soLinesById = order.Lines.ToDictionary(l => l.Id);
            var itemCodes = await _dbContext.Items
                .AsNoTracking()
                .Where(i => order.Lines.Select(l => l.ItemId).Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);

            var staged = new List<DeliveryLine>(activeInputs.Count);

            foreach (var input in activeInputs)
            {
                if (!soLinesById.TryGetValue(input.SoLineId, out var soLine))
                {
                    throw new BusinessException(
                        "One or more lines do not belong to the selected sales order.");
                }

                var code = itemCodes.GetValueOrDefault(soLine.ItemId, soLine.ItemId.ToString());
                var pendingBase = decimal.Round(soLine.QtyBase - soLine.DeliveredQtyBase, 4);

                if (pendingBase <= 0m)
                {
                    throw new BusinessException(
                        $"Item '{code}' has already been fully delivered on this order.");
                }

                var factor = soLine.Qty > 0m ? soLine.QtyBase / soLine.Qty : 1m;
                var qtyBase = decimal.Round(input.Qty * factor, 4);

                if (qtyBase <= 0m)
                {
                    throw new BusinessException($"Delivery quantity for item '{code}' is too small.");
                }

                if (qtyBase > pendingBase)
                {
                    var pendingInUom = factor > 0m
                        ? decimal.Round(pendingBase / factor, 4)
                        : pendingBase;

                    throw new BusinessException(
                        $"Delivery quantity for item '{code}' exceeds the pending quantity " +
                        $"of {pendingInUom:0.####}.");
                }

                var isBaseCurrency = string.Equals(
                    order.CurrencyCode,
                    CurrencyCatalog.BaseCurrency,
                    StringComparison.OrdinalIgnoreCase);
                var unitPriceFc = soLine.UnitPriceFc > 0m || !isBaseCurrency
                    ? soLine.UnitPriceFc
                    : soLine.UnitPrice;

                var grossPkr = decimal.Round(input.Qty * soLine.UnitPrice, 2);
                var lineTotalPkr = decimal.Round(grossPkr * (1m - (soLine.DiscountPercent / 100m)), 2);

                var grossFc = decimal.Round(input.Qty * unitPriceFc, 2);
                var lineTotalFc = decimal.Round(grossFc * (1m - (soLine.DiscountPercent / 100m)), 2);

                staged.Add(new DeliveryLine
                {
                    SoLineId = soLine.Id,
                    ItemId = soLine.ItemId,
                    UomId = soLine.UomId,
                    Qty = input.Qty,
                    QtyBase = qtyBase,
                    UnitPrice = soLine.UnitPrice,
                    UnitPriceFc = unitPriceFc,
                    DiscountPercent = soLine.DiscountPercent,
                    TaxPercent = soLine.TaxPercent,
                    LineTotal = lineTotalPkr,
                    LineTotalFc = lineTotalFc
                });
            }

            var deliveryNo = await _documentSequence.NextAsync(
                DocumentTypes.Delivery,
                DocumentTypes.Delivery,
                date,
                cancellationToken);

            var delivery = new Delivery
            {
                DeliveryNo = deliveryNo,
                SoId = order.Id,
                CustomerId = order.CustomerId,
                WarehouseId = warehouseId,
                Date = date.Date,
                Status = StockDocumentStatus.Posted,
                VehicleNo = Trim(vehicleNo, 50),
                Remarks = Trim(remarks, 500),
                PostedAtUtc = DateTime.UtcNow
            };

            foreach (var line in staged)
            {
                delivery.Lines.Add(line);
            }

            _dbContext.Deliveries.Add(delivery);
            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var line in delivery.Lines)
            {
                var costUsed = await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = warehouseId,
                        Type = MovementType.SaleIssue,
                        QtyBase = -line.QtyBase,
                        Date = date.Date,
                        ReferenceType = DocumentTypes.Delivery,
                        ReferenceId = delivery.Id,
                        ReferenceNo = deliveryNo,
                        Remarks = $"Against {order.SoNo}"
                    },
                    cancellationToken);

                line.CostAtSale = costUsed;
                line.LineCost = decimal.Round(costUsed * line.QtyBase, 2);

                var soLine = soLinesById[line.SoLineId];
                soLine.DeliveredQtyBase = decimal.Round(soLine.DeliveredQtyBase + line.QtyBase, 4);
            }

            order.Status = order.Lines.All(l => l.DeliveredQtyBase >= l.QtyBase)
                ? SalesOrderStatus.Delivered
                : SalesOrderStatus.PartiallyDelivered;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new DeliveryResult(delivery.Id, deliveryNo, order.Status);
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
                "The delivery number was taken by another user. Reload the page and try again.");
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
            var delivery = await _dbContext.Deliveries
                .Include(d => d.Lines)
                .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

            if (delivery is null)
            {
                throw new BusinessException("The delivery was not found.");
            }

            if (delivery.Status != StockDocumentStatus.Posted)
            {
                throw new BusinessException("Only a posted delivery can be cancelled.");
            }

            var hasInvoice = await _dbContext.Invoices
                .AnyAsync(i => i.DeliveryId == id && i.Status != InvoiceStatus.Cancelled, cancellationToken);

            if (hasInvoice)
            {
                throw new BusinessException(
                    "This delivery has an invoice. Cancel the invoice first.");
            }

            var order = await _dbContext.SalesOrders
                .Include(s => s.Lines)
                .FirstOrDefaultAsync(s => s.Id == delivery.SoId, cancellationToken);

            var soLinesById = order?.Lines.ToDictionary(l => l.Id);

            foreach (var line in delivery.Lines)
            {
                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = line.ItemId,
                        WarehouseId = delivery.WarehouseId,
                        Type = MovementType.SaleReturn,
                        QtyBase = line.QtyBase,
                        UnitCost = line.CostAtSale,
                        Date = DateTime.Today,
                        ReferenceType = DocumentTypes.Delivery,
                        ReferenceId = delivery.Id,
                        ReferenceNo = delivery.DeliveryNo,
                        Remarks = $"Cancellation of {delivery.DeliveryNo}"
                    },
                    cancellationToken);

                if (soLinesById is not null && soLinesById.TryGetValue(line.SoLineId, out var soLine))
                {
                    soLine.DeliveredQtyBase = Math.Max(
                        0m,
                        decimal.Round(soLine.DeliveredQtyBase - line.QtyBase, 4));
                }
            }

            if (order is not null && order.Status != SalesOrderStatus.Cancelled)
            {
                if (order.Lines.All(l => l.DeliveredQtyBase <= 0m))
                {
                    order.Status = SalesOrderStatus.Confirmed;
                }
                else if (order.Lines.All(l => l.DeliveredQtyBase >= l.QtyBase))
                {
                    order.Status = SalesOrderStatus.Delivered;
                }
                else
                {
                    order.Status = SalesOrderStatus.PartiallyDelivered;
                }
            }

            delivery.Status = StockDocumentStatus.Cancelled;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Stock was changed by another user while cancelling the delivery. Try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<DeliveryDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.Deliveries
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == header.CustomerId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == header.WarehouseId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var soNo = await _dbContext.SalesOrders
            .AsNoTracking()
            .Where(s => s.Id == header.SoId)
            .Select(s => s.SoNo)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var invoice = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.DeliveryId == id && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new { i.Id, i.InvoiceNo })
            .FirstOrDefaultAsync(cancellationToken);

        var lineData = await _dbContext.DeliveryLines
            .AsNoTracking()
            .Where(l => l.DeliveryId == id)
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

                return new DeliveryLineDetails(
                    l.Id,
                    l.SoLineId,
                    l.ItemId,
                    item?.Code ?? string.Empty,
                    item?.Name ?? string.Empty,
                    uoms.GetValueOrDefault(l.UomId, string.Empty),
                    baseUomName,
                    l.Qty,
                    l.QtyBase,
                    l.UnitPrice,
                    l.DiscountPercent,
                    l.TaxPercent,
                    l.LineTotal,
                    l.CostAtSale,
                    l.LineCost);
            })
            .ToList();

        var subTotal = lines.Sum(l => l.LineTotal);
        var taxTotal = lines.Sum(l => decimal.Round(l.LineTotal * l.TaxPercent / 100m, 2));

        return new DeliveryDetails(
            header.Id,
            header.DeliveryNo,
            header.SoId,
            soNo,
            header.CustomerId,
            customer,
            header.WarehouseId,
            warehouse,
            header.Date,
            header.Status,
            header.VehicleNo,
            header.Remarks,
            header.PostedAtUtc,
            invoice?.Id,
            invoice?.InvoiceNo,
            subTotal,
            taxTotal,
            subTotal + taxTotal,
            lines);
    }

    public async Task<IPagedList<DeliveryListRow>> SearchAsync(
        DeliverySearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var deliveries =
            from d in _dbContext.Deliveries.AsNoTracking()
            join c in _dbContext.Customers.AsNoTracking() on d.CustomerId equals c.Id
            join w in _dbContext.Warehouses.AsNoTracking() on d.WarehouseId equals w.Id
            join s in _dbContext.SalesOrders.AsNoTracking() on d.SoId equals s.Id
            select new
            {
                d,
                CustomerName = c.Name,
                WarehouseName = w.Name,
                s.SoNo
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var pattern = $"%{search}%";
            deliveries = deliveries.Where(x =>
                EF.Functions.ILike(x.d.DeliveryNo, pattern)
                || EF.Functions.ILike(x.SoNo, pattern)
                || EF.Functions.ILike(x.CustomerName, pattern)
                || (x.d.VehicleNo != null && EF.Functions.ILike(x.d.VehicleNo, pattern))
                || (x.d.Remarks != null && EF.Functions.ILike(x.d.Remarks, pattern)));
        }

        if (Enum.TryParse<StockDocumentStatus>(query.Status, ignoreCase: true, out var status))
        {
            deliveries = deliveries.Where(x => x.d.Status == status);
        }

        if (query.CustomerId.HasValue)
        {
            deliveries = deliveries.Where(x => x.d.CustomerId == query.CustomerId.Value);
        }

        deliveries = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("deliveryno", "asc") => deliveries.OrderBy(x => x.d.DeliveryNo),
            ("deliveryno", _) => deliveries.OrderByDescending(x => x.d.DeliveryNo),
            ("sono", "asc") => deliveries.OrderBy(x => x.SoNo).ThenByDescending(x => x.d.Id),
            ("sono", _) => deliveries.OrderByDescending(x => x.SoNo).ThenByDescending(x => x.d.Id),
            ("customer", "asc") => deliveries.OrderBy(x => x.CustomerName).ThenByDescending(x => x.d.Id),
            ("customer", _) => deliveries.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.d.Id),
            ("warehouse", "asc") => deliveries.OrderBy(x => x.WarehouseName).ThenByDescending(x => x.d.Id),
            ("warehouse", _) => deliveries.OrderByDescending(x => x.WarehouseName).ThenByDescending(x => x.d.Id),
            ("date", "asc") => deliveries.OrderBy(x => x.d.Date).ThenBy(x => x.d.Id),
            _ => deliveries.OrderByDescending(x => x.d.Date).ThenByDescending(x => x.d.Id)
        };

        var page = await deliveries
            .Select(x => new
            {
                x.d.Id,
                x.d.DeliveryNo,
                x.d.Date,
                x.SoNo,
                x.CustomerName,
                x.WarehouseName,
                x.d.Status,
                Total = _dbContext.DeliveryLines
                    .Where(l => l.DeliveryId == x.d.Id)
                    .Sum(l => (decimal?)(l.LineTotal * (1m + (l.TaxPercent / 100m)))) ?? 0m,
                LineCount = _dbContext.DeliveryLines.Count(l => l.DeliveryId == x.d.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new DeliveryListRow(
                x.Id,
                x.DeliveryNo,
                x.Date,
                x.SoNo,
                x.CustomerName,
                x.WarehouseName,
                x.Status.DisplayName(),
                decimal.Round(x.Total, 2),
                x.LineCount))
            .ToList();

        return PagedList<DeliveryListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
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
