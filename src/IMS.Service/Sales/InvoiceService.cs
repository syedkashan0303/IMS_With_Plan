using IMS.Core.Constants;
using IMS.Core.Domain.Sales;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Sales;

public sealed record InvoiceResult(int Id, string InvoiceNo);

public sealed record InvoiceableDeliveryOption(
    int Id,
    string DeliveryNo,
    DateTime Date,
    string SoNo,
    string Customer,
    decimal Total,
    int LineCount);

public sealed record InvoiceLineDetails(
    int Id,
    int ItemId,
    string Code,
    string Name,
    string Uom,
    string BaseUom,
    decimal Qty,
    decimal QtyBase,
    decimal UnitPrice,
    decimal TaxPercent,
    decimal LineTotal,
    decimal CostAtSale,
    decimal LineCost);

public sealed record InvoicePaymentInstallment(
    int PaymentId,
    string PayNo,
    DateTime Date,
    decimal Amount,
    PaymentMethod Method,
    string? RefNo,
    DateTime? NextPaymentDate,
    string? Remarks,
    bool IsCancelled,
    DateTime? CancelledAtUtc);

public sealed record InvoiceDetails(
    int Id,
    string InvoiceNo,
    int DeliveryId,
    string DeliveryNo,
    int SoId,
    string SoNo,
    int CustomerId,
    string Customer,
    DateTime Date,
    DateTime DueDate,
    InvoiceStatus Status,
    decimal SubTotal,
    decimal TaxTotal,
    decimal Total,
    decimal PaidAmount,
    string? Remarks,
    DateTime? PostedAtUtc,
    IReadOnlyList<InvoiceLineDetails> Lines,
    IReadOnlyList<InvoicePaymentInstallment> Payments)
{
    public decimal Outstanding => decimal.Round(Total - PaidAmount, 2);

    public decimal TotalCost => Lines.Sum(l => l.LineCost);

    public decimal GrossProfit => decimal.Round(SubTotal - TotalCost, 2);

    public int ActivePaymentCount => Payments.Count(p => !p.IsCancelled);

    public DateTime? NextPaymentDate =>
        Status != InvoiceStatus.Cancelled && Outstanding > 0m
            ? Payments
                .Where(p => !p.IsCancelled && p.NextPaymentDate.HasValue)
                .OrderByDescending(p => p.Date)
                .ThenByDescending(p => p.PaymentId)
                .Select(p => p.NextPaymentDate)
                .FirstOrDefault()
            : null;
}

public sealed record InvoiceListRow(
    int Id,
    string InvoiceNo,
    DateTime Date,
    DateTime DueDate,
    string DeliveryNo,
    string SoNo,
    string Customer,
    string Status,
    decimal Total,
    decimal PaidAmount,
    decimal Outstanding,
    int LineCount);

public sealed class InvoiceSearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int? CustomerId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IInvoiceService
{
    Task<IReadOnlyList<InvoiceableDeliveryOption>> GetInvoiceableDeliveriesAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bills a posted delivery in one step: quantity from the delivery, price and tax from its lines,
    /// due date from the customer's payment terms (plan §8.5).
    /// </summary>
    Task<InvoiceResult> CreateFromDeliveryAsync(
        int deliveryId,
        DateTime date,
        string? remarks,
        CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task<InvoiceDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<InvoiceListRow>> SearchAsync(
        InvoiceSearchQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Customer invoices (plan §8.5). An invoice always comes from a delivery, so the customer is billed
/// only for goods that already left the warehouse, and the cost at sale is copied for profit reports.
/// </summary>
public class InvoiceService : IInvoiceService
{
    private readonly AppDbContext _dbContext;
    private readonly IDocumentSequenceService _documentSequence;

    public InvoiceService(AppDbContext dbContext, IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _documentSequence = documentSequence;
    }

    public async Task<IReadOnlyList<InvoiceableDeliveryOption>> GetInvoiceableDeliveriesAsync(
        CancellationToken cancellationToken = default)
    {
        var deliveries = await (
                from d in _dbContext.Deliveries.AsNoTracking()
                join s in _dbContext.SalesOrders.AsNoTracking() on d.SoId equals s.Id
                join c in _dbContext.Customers.AsNoTracking() on d.CustomerId equals c.Id
                where d.Status == StockDocumentStatus.Posted
                      && !_dbContext.Invoices.Any(i =>
                          i.DeliveryId == d.Id && i.Status != InvoiceStatus.Cancelled)
                orderby d.Date descending, d.Id descending
                select new
                {
                    d.Id,
                    d.DeliveryNo,
                    d.Date,
                    s.SoNo,
                    CustomerName = c.Name,
                    Total = _dbContext.DeliveryLines
                        .Where(l => l.DeliveryId == d.Id)
                        .Sum(l => (decimal?)(l.LineTotal * (1m + (l.TaxPercent / 100m)))) ?? 0m,
                    LineCount = _dbContext.DeliveryLines.Count(l => l.DeliveryId == d.Id)
                })
            .ToListAsync(cancellationToken);

        return deliveries
            .Select(d => new InvoiceableDeliveryOption(
                d.Id,
                d.DeliveryNo,
                d.Date,
                d.SoNo,
                d.CustomerName,
                decimal.Round(d.Total, 2),
                d.LineCount))
            .ToList();
    }

    public async Task<InvoiceResult> CreateFromDeliveryAsync(
        int deliveryId,
        DateTime date,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        if (date == default)
        {
            throw new BusinessException("Enter the invoice date.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var delivery = await _dbContext.Deliveries
                .Include(d => d.Lines)
                .FirstOrDefaultAsync(d => d.Id == deliveryId, cancellationToken);

            if (delivery is null)
            {
                throw new BusinessException("The delivery was not found.");
            }

            if (delivery.Status != StockDocumentStatus.Posted)
            {
                throw new BusinessException("Only a posted delivery can be invoiced.");
            }

            if (date.Date < delivery.Date.Date)
            {
                throw new BusinessException("The invoice date cannot be before the delivery date.");
            }

            var alreadyInvoiced = await _dbContext.Invoices
                .AnyAsync(i => i.DeliveryId == deliveryId && i.Status != InvoiceStatus.Cancelled,
                    cancellationToken);

            if (alreadyInvoiced)
            {
                throw new BusinessException("This delivery has already been invoiced.");
            }

            if (delivery.Lines.Count == 0)
            {
                throw new BusinessException("This delivery has no lines to invoice.");
            }

            var customer = await _dbContext.Customers
                .AsNoTracking()
                .Where(c => c.Id == delivery.CustomerId)
                .Select(c => new { c.PaymentTermsDays })
                .FirstOrDefaultAsync(cancellationToken);

            if (customer is null)
            {
                throw new BusinessException("The customer was not found.");
            }

            var invoiceNo = await _documentSequence.NextAsync(
                DocumentTypes.Invoice,
                DocumentTypes.Invoice,
                date,
                cancellationToken);

            var invoice = new Invoice
            {
                InvoiceNo = invoiceNo,
                DeliveryId = delivery.Id,
                SoId = delivery.SoId,
                CustomerId = delivery.CustomerId,
                Date = date.Date,
                DueDate = date.Date.AddDays(Math.Max(0, customer.PaymentTermsDays)),
                Status = InvoiceStatus.Unpaid,
                Remarks = Trim(remarks, 500),
                PostedAtUtc = DateTime.UtcNow
            };

            var order = await _dbContext.SalesOrders
                .FirstOrDefaultAsync(s => s.Id == delivery.SoId, cancellationToken);

            var isBaseCurrency = order is null || string.Equals(
                order.CurrencyCode,
                CurrencyCatalog.BaseCurrency,
                StringComparison.OrdinalIgnoreCase);

            foreach (var line in delivery.Lines)
            {
                var lineUnitPriceFc = line.UnitPriceFc > 0m || !isBaseCurrency
                    ? line.UnitPriceFc
                    : line.UnitPrice;
                var lineTotalFc = line.LineTotalFc > 0m || !isBaseCurrency
                    ? line.LineTotalFc
                    : line.LineTotal;

                invoice.Lines.Add(new InvoiceLine
                {
                    DeliveryLineId = line.Id,
                    ItemId = line.ItemId,
                    UomId = line.UomId,
                    Qty = line.Qty,
                    QtyBase = line.QtyBase,
                    UnitPrice = line.UnitPrice,
                    UnitPriceFc = lineUnitPriceFc,
                    TaxPercent = line.TaxPercent,
                    LineTotal = line.LineTotal,
                    LineTotalFc = lineTotalFc,
                    CostAtSale = line.CostAtSale,
                    LineCost = line.LineCost
                });
            }

            invoice.OrderScope = order?.OrderScope ?? TradeScope.National;
            invoice.Country = order?.Country ?? CurrencyCatalog.BaseCountry;
            invoice.CurrencyCode = order?.CurrencyCode ?? CurrencyCatalog.BaseCurrency;

            if (isBaseCurrency)
            {
                var subTotal = invoice.Lines.Sum(l => l.LineTotal);
                var taxTotal = invoice.Lines.Sum(l => decimal.Round(l.LineTotal * l.TaxPercent / 100m, 2));
                var total = subTotal + taxTotal;

                invoice.SubTotal = subTotal;
                invoice.TaxTotal = taxTotal;
                invoice.Total = total;
                invoice.TotalFc = total;
            }
            else if (delivery.Lines.Any(l => l.UnitPriceFc > 0m || l.LineTotalFc > 0m))
            {
                var subTotalFc = invoice.Lines.Sum(l => l.LineTotalFc);
                var taxTotalFc = invoice.Lines.Sum(l => decimal.Round(l.LineTotalFc * l.TaxPercent / 100m, 2));
                invoice.TotalFc = subTotalFc + taxTotalFc;

                invoice.SubTotal = invoice.Lines.Sum(l => l.LineTotal);
                invoice.TaxTotal = invoice.Lines.Sum(l => decimal.Round(l.LineTotal * l.TaxPercent / 100m, 2));
                invoice.Total = invoice.SubTotal + invoice.TaxTotal;
            }
            else
            {
                // Legacy fallback for international orders created before per-line PKR columns existed.
                var subTotalFc = invoice.Lines.Sum(l => l.LineTotal);
                var taxTotalFc = invoice.Lines.Sum(l => decimal.Round(l.LineTotal * l.TaxPercent / 100m, 2));
                var totalFc = subTotalFc + taxTotalFc;
                invoice.TotalFc = totalFc;

                if (order is not null && order.TotalFc > 0m)
                {
                    var totalPkr = decimal.Round(order.Total * (totalFc / order.TotalFc), 2);
                    invoice.Total = totalPkr;
                    invoice.TaxTotal = totalFc > 0m ? decimal.Round(totalPkr * (taxTotalFc / totalFc), 2) : 0m;
                    invoice.SubTotal = totalPkr - invoice.TaxTotal;
                }
                else
                {
                    invoice.SubTotal = subTotalFc;
                    invoice.TaxTotal = taxTotalFc;
                    invoice.Total = totalFc;
                }
            }

            if (invoice.Total <= 0m)
            {
                invoice.Status = InvoiceStatus.Paid;
            }

            _dbContext.Invoices.Add(invoice);

            if (order is not null && order.Status == SalesOrderStatus.Delivered)
            {
                order.Status = SalesOrderStatus.Invoiced;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new InvoiceResult(invoice.Id, invoiceNo);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The invoice number was taken by another user. Reload the page and try again.");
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
            // Read the invoice from the database, not the change tracker: a payment made earlier in
            // the same unit of work updates the paid amount with ExecuteUpdate.
            var invoice = await _dbContext.Invoices
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

            if (invoice is null)
            {
                throw new BusinessException("The invoice was not found.");
            }

            if (invoice.Status == InvoiceStatus.Cancelled)
            {
                throw new BusinessException("This invoice is already cancelled.");
            }

            if (invoice.PaidAmount > 0m)
            {
                throw new BusinessException(
                    "This invoice has customer payments allocated to it and cannot be cancelled.");
            }

            var cancelled = await _dbContext.Invoices
                .Where(i => i.Id == id
                            && i.Status != InvoiceStatus.Cancelled
                            && i.PaidAmount <= 0m)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(i => i.Status, InvoiceStatus.Cancelled),
                    cancellationToken);

            if (cancelled != 1)
            {
                throw new BusinessException(
                    "The invoice changed while cancelling it. Reload the page and try again.");
            }

            var otherActiveInvoices = await _dbContext.Invoices
                .AnyAsync(i => i.SoId == invoice.SoId
                               && i.Id != invoice.Id
                               && i.Status != InvoiceStatus.Cancelled,
                    cancellationToken);

            if (!otherActiveInvoices)
            {
                await _dbContext.SalesOrders
                    .Where(s => s.Id == invoice.SoId && s.Status == SalesOrderStatus.Invoiced)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(s => s.Status, SalesOrderStatus.Delivered),
                        cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<InvoiceDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == header.CustomerId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var deliveryNo = await _dbContext.Deliveries
            .AsNoTracking()
            .Where(d => d.Id == header.DeliveryId)
            .Select(d => d.DeliveryNo)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var soNo = await _dbContext.SalesOrders
            .AsNoTracking()
            .Where(s => s.Id == header.SoId)
            .Select(s => s.SoNo)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var lineData = await _dbContext.InvoiceLines
            .AsNoTracking()
            .Where(l => l.InvoiceId == id)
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

                return new InvoiceLineDetails(
                    l.Id,
                    l.ItemId,
                    item?.Code ?? string.Empty,
                    item?.Name ?? string.Empty,
                    uoms.GetValueOrDefault(l.UomId, string.Empty),
                    baseUomName,
                    l.Qty,
                    l.QtyBase,
                    l.UnitPrice,
                    l.TaxPercent,
                    l.LineTotal,
                    l.CostAtSale,
                    l.LineCost);
            })
            .ToList();

        var payments = await (
                from a in _dbContext.CustomerPaymentAllocations.AsNoTracking()
                join p in _dbContext.CustomerPayments.AsNoTracking() on a.PaymentId equals p.Id
                where a.InvoiceId == id
                orderby p.Date, p.Id
                select new InvoicePaymentInstallment(
                    p.Id,
                    p.PayNo,
                    p.Date,
                    a.Amount,
                    p.Method,
                    p.RefNo,
                    p.NextPaymentDate,
                    p.Remarks,
                    p.IsCancelled,
                    p.CancelledAtUtc))
            .ToListAsync(cancellationToken);

        return new InvoiceDetails(
            header.Id,
            header.InvoiceNo,
            header.DeliveryId,
            deliveryNo,
            header.SoId,
            soNo,
            header.CustomerId,
            customer,
            header.Date,
            header.DueDate,
            header.Status,
            header.SubTotal,
            header.TaxTotal,
            header.Total,
            header.PaidAmount,
            header.Remarks,
            header.PostedAtUtc,
            lines,
            payments);
    }

    public async Task<IPagedList<InvoiceListRow>> SearchAsync(
        InvoiceSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var invoices =
            from i in _dbContext.Invoices.AsNoTracking()
            join c in _dbContext.Customers.AsNoTracking() on i.CustomerId equals c.Id
            join d in _dbContext.Deliveries.AsNoTracking() on i.DeliveryId equals d.Id
            join s in _dbContext.SalesOrders.AsNoTracking() on i.SoId equals s.Id
            select new
            {
                i,
                CustomerName = c.Name,
                d.DeliveryNo,
                s.SoNo
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var pattern = $"%{search}%";
            invoices = invoices.Where(x =>
                EF.Functions.ILike(x.i.InvoiceNo, pattern)
                || EF.Functions.ILike(x.CustomerName, pattern)
                || EF.Functions.ILike(x.DeliveryNo, pattern)
                || EF.Functions.ILike(x.SoNo, pattern));
        }

        if (Enum.TryParse<InvoiceStatus>(query.Status, ignoreCase: true, out var status))
        {
            invoices = invoices.Where(x => x.i.Status == status);
        }

        if (query.CustomerId.HasValue)
        {
            invoices = invoices.Where(x => x.i.CustomerId == query.CustomerId.Value);
        }

        invoices = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("invoiceno", "asc") => invoices.OrderBy(x => x.i.InvoiceNo),
            ("invoiceno", _) => invoices.OrderByDescending(x => x.i.InvoiceNo),
            ("customer", "asc") => invoices.OrderBy(x => x.CustomerName).ThenByDescending(x => x.i.Id),
            ("customer", _) => invoices.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.i.Id),
            ("duedate", "asc") => invoices.OrderBy(x => x.i.DueDate).ThenBy(x => x.i.Id),
            ("duedate", _) => invoices.OrderByDescending(x => x.i.DueDate).ThenByDescending(x => x.i.Id),
            ("total", "asc") => invoices.OrderBy(x => x.i.Total).ThenByDescending(x => x.i.Id),
            ("total", _) => invoices.OrderByDescending(x => x.i.Total).ThenByDescending(x => x.i.Id),
            ("status", "asc") => invoices.OrderBy(x => x.i.Status).ThenBy(x => x.i.Date),
            ("status", _) => invoices.OrderByDescending(x => x.i.Status).ThenByDescending(x => x.i.Date),
            ("date", "asc") => invoices.OrderBy(x => x.i.Date).ThenBy(x => x.i.Id),
            _ => invoices.OrderByDescending(x => x.i.Date).ThenByDescending(x => x.i.Id)
        };

        var page = await invoices
            .Select(x => new
            {
                x.i.Id,
                x.i.InvoiceNo,
                x.i.Date,
                x.i.DueDate,
                x.DeliveryNo,
                x.SoNo,
                x.CustomerName,
                x.i.Status,
                x.i.Total,
                x.i.PaidAmount,
                LineCount = _dbContext.InvoiceLines.Count(l => l.InvoiceId == x.i.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new InvoiceListRow(
                x.Id,
                x.InvoiceNo,
                x.Date,
                x.DueDate,
                x.DeliveryNo,
                x.SoNo,
                x.CustomerName,
                x.Status.DisplayName(),
                x.Total,
                x.PaidAmount,
                decimal.Round(x.Total - x.PaidAmount, 2),
                x.LineCount))
            .ToList();

        return PagedList<InvoiceListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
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
