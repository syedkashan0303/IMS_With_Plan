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

public sealed record CustomerOutstandingInvoice(
    int InvoiceId,
    string InvoiceNo,
    DateTime InvoiceDate,
    string DeliveryNo,
    string SoNo,
    decimal Total,
    decimal PaidAmount,
    decimal Outstanding,
    DateTime DueDate);

public sealed record CustomerPaymentAllocationInput(int InvoiceId, decimal Amount);

public sealed record CustomerPaymentResult(int Id, string PayNo, decimal Amount);

public sealed record CustomerPaymentAllocationDetails(
    int InvoiceId,
    string InvoiceNo,
    DateTime InvoiceDate,
    decimal InvoiceTotal,
    decimal Amount);

public sealed record CustomerPaymentDetails(
    int Id,
    string PayNo,
    int CustomerId,
    string Customer,
    DateTime Date,
    decimal Amount,
    PaymentMethod Method,
    string? RefNo,
    DateTime? NextPaymentDate,
    string? Remarks,
    bool IsCancelled,
    DateTime? CancelledAtUtc,
    IReadOnlyList<CustomerPaymentAllocationDetails> Allocations);

public sealed record CustomerPaymentListRow(
    int Id,
    string PayNo,
    DateTime Date,
    string Customer,
    string Method,
    string? RefNo,
    decimal Amount,
    int InvoiceCount,
    bool IsCancelled);

public sealed class CustomerPaymentSearchQuery
{
    public string? Search { get; set; }

    public int? CustomerId { get; set; }

    public string? Method { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class CustomerLedgerQuery
{
    public int CustomerId { get; set; }

    public DateTime? From { get; set; }

    public DateTime? To { get; set; }
}

public sealed record CustomerLedgerRow(
    DateTime Date,
    string Type,
    string Reference,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal Balance);

public sealed record CustomerLedgerPage(
    int CustomerId,
    string Customer,
    DateTime? From,
    DateTime? To,
    decimal OpeningBalance,
    IReadOnlyList<CustomerLedgerRow> Rows,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);

public interface ICustomerPaymentService
{
    Task<IReadOnlyList<CustomerOutstandingInvoice>> GetOutstandingInvoicesAsync(
        int customerId,
        CancellationToken cancellationToken = default);

    Task<CustomerPaymentResult> CreateAsync(
        int customerId,
        DateTime date,
        decimal amount,
        PaymentMethod method,
        string? refNo,
        string? remarks,
        IReadOnlyList<CustomerPaymentAllocationInput> allocations,
        CancellationToken cancellationToken = default,
        DateTime? nextPaymentDate = null);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task<CustomerPaymentDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<CustomerPaymentListRow>> SearchAsync(
        CustomerPaymentSearchQuery query,
        CancellationToken cancellationToken = default);

    Task<CustomerLedgerPage> GetLedgerAsync(
        CustomerLedgerQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Customer payments (plan §8.5): a payment is fully allocated over outstanding invoices, which keeps
/// each invoice at Unpaid, Partially paid or Paid. Cancelling a payment reverses its allocations.
/// Customer ledger: opening receivable + invoices − payments.
/// </summary>
public class CustomerPaymentService : ICustomerPaymentService
{
    private readonly AppDbContext _dbContext;
    private readonly IDocumentSequenceService _documentSequence;

    public CustomerPaymentService(AppDbContext dbContext, IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _documentSequence = documentSequence;
    }

    public async Task<IReadOnlyList<CustomerOutstandingInvoice>> GetOutstandingInvoicesAsync(
        int customerId,
        CancellationToken cancellationToken = default)
    {
        if (customerId <= 0)
        {
            return Array.Empty<CustomerOutstandingInvoice>();
        }

        var invoices = await (
                from i in _dbContext.Invoices.AsNoTracking()
                join d in _dbContext.Deliveries.AsNoTracking() on i.DeliveryId equals d.Id
                join s in _dbContext.SalesOrders.AsNoTracking() on i.SoId equals s.Id
                where i.CustomerId == customerId
                      && i.Status != InvoiceStatus.Cancelled
                      && i.Total > i.PaidAmount
                orderby i.Date, i.Id
                select new
                {
                    i.Id,
                    i.InvoiceNo,
                    i.Date,
                    d.DeliveryNo,
                    s.SoNo,
                    i.Total,
                    i.PaidAmount,
                    i.DueDate
                })
            .ToListAsync(cancellationToken);

        return invoices
            .Select(i => new CustomerOutstandingInvoice(
                i.Id,
                i.InvoiceNo,
                i.Date,
                i.DeliveryNo,
                i.SoNo,
                i.Total,
                i.PaidAmount,
                decimal.Round(i.Total - i.PaidAmount, 2),
                i.DueDate))
            .ToList();
    }

    public async Task<CustomerPaymentResult> CreateAsync(
        int customerId,
        DateTime date,
        decimal amount,
        PaymentMethod method,
        string? refNo,
        string? remarks,
        IReadOnlyList<CustomerPaymentAllocationInput> allocations,
        CancellationToken cancellationToken = default,
        DateTime? nextPaymentDate = null)
    {
        if (customerId <= 0)
        {
            throw new BusinessException("Select a customer.");
        }

        if (date == default)
        {
            date = DateTime.Today;
        }

        if (nextPaymentDate.HasValue && nextPaymentDate.Value.Date < date.Date)
        {
            throw new BusinessException("The next payment date cannot be before the payment date.");
        }

        amount = decimal.Round(amount, 2);
        if (amount <= 0m)
        {
            throw new BusinessException("The payment amount must be greater than zero.");
        }

        EntryLimits.Amount(amount, "The payment amount");

        if (!Enum.IsDefined(method))
        {
            throw new BusinessException("Select a valid payment method.");
        }

        if (allocations.Count == 0)
        {
            throw new BusinessException("Allocate the payment to at least one invoice.");
        }

        var grouped = allocations
            .Where(a => a.InvoiceId > 0)
            .GroupBy(a => a.InvoiceId)
            .Select(g => new CustomerPaymentAllocationInput(g.Key, decimal.Round(g.Sum(a => a.Amount), 2)))
            .Where(a => a.Amount > 0m)
            .ToList();

        if (grouped.Count == 0)
        {
            throw new BusinessException("Allocate the payment to at least one invoice.");
        }

        var allocated = grouped.Sum(a => a.Amount);
        if (allocated != amount)
        {
            throw new BusinessException(
                $"The allocated amount {allocated:0.00} must equal the payment amount {amount:0.00}.");
        }

        var customerExists = await _dbContext.Customers
            .AnyAsync(c => c.Id == customerId, cancellationToken);

        if (!customerExists)
        {
            throw new BusinessException("The customer was not found.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var invoiceIds = grouped.Select(a => a.InvoiceId).ToList();
            // Read-only validation copy: the paid amounts are changed with ExecuteUpdate below, so a
            // tracked entity here would keep the old values for the rest of the request.
            var invoices = await _dbContext.Invoices
                .AsNoTracking()
                .Where(i => invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            foreach (var allocation in grouped)
            {
                if (!invoices.TryGetValue(allocation.InvoiceId, out var invoice))
                {
                    throw new BusinessException("One of the selected invoices was not found.");
                }

                if (invoice.CustomerId != customerId)
                {
                    throw new BusinessException(
                        "A payment can only be allocated to invoices of the same customer.");
                }

                if (invoice.Status == InvoiceStatus.Cancelled)
                {
                    throw new BusinessException(
                        $"Invoice {invoice.InvoiceNo} is cancelled and cannot be paid.");
                }

                var outstanding = decimal.Round(invoice.Total - invoice.PaidAmount, 2);
                if (allocation.Amount > outstanding)
                {
                    throw new BusinessException(
                        $"The allocation for {invoice.InvoiceNo} exceeds its outstanding amount of {outstanding:0.00}.");
                }
            }

            var payNo = await _documentSequence.NextAsync(
                DocumentTypes.Payment,
                DocumentTypes.Payment,
                date,
                cancellationToken);

            var payment = new CustomerPayment
            {
                PayNo = payNo,
                CustomerId = customerId,
                Date = date.Date,
                Amount = amount,
                Method = method,
                RefNo = Trim(refNo, 50),
                NextPaymentDate = nextPaymentDate?.Date,
                Remarks = Trim(remarks, 500)
            };

            foreach (var allocation in grouped)
            {
                // Update the paid amount atomically and only while the outstanding balance is still
                // enough, so two users paying the same invoice cannot overpay it.
                var updated = await _dbContext.Invoices
                    .Where(i => i.Id == allocation.InvoiceId
                                && i.Status != InvoiceStatus.Cancelled
                                && i.Total - i.PaidAmount >= allocation.Amount)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            i => i.PaidAmount,
                            i => i.PaidAmount + allocation.Amount),
                        cancellationToken);

                if (updated != 1)
                {
                    throw new BusinessException(
                        "An invoice balance changed while saving the payment. Reload the page and try again.");
                }

                await RefreshInvoiceStatusAsync(allocation.InvoiceId, cancellationToken);

                payment.Allocations.Add(new CustomerPaymentAllocation
                {
                    InvoiceId = allocation.InvoiceId,
                    Amount = allocation.Amount
                });
            }

            _dbContext.CustomerPayments.Add(payment);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await RefreshOrderPaymentStatusAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return new CustomerPaymentResult(payment.Id, payment.PayNo, payment.Amount);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The payment number was taken by another user. Reload the page and try again.");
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
            var payment = await _dbContext.CustomerPayments
                .Include(p => p.Allocations)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (payment is null)
            {
                throw new BusinessException("The customer payment was not found.");
            }

            if (payment.IsCancelled)
            {
                throw new BusinessException("This customer payment is already cancelled.");
            }

            foreach (var allocation in payment.Allocations)
            {
                var updated = await _dbContext.Invoices
                    .Where(i => i.Id == allocation.InvoiceId && i.PaidAmount >= allocation.Amount)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            i => i.PaidAmount,
                            i => i.PaidAmount - allocation.Amount),
                        cancellationToken);

                if (updated != 1)
                {
                    throw new BusinessException(
                        "An invoice balance was changed by another user. Reload the page and try again.");
                }

                await RefreshInvoiceStatusAsync(allocation.InvoiceId, cancellationToken);
            }

            payment.IsCancelled = true;
            payment.CancelledAtUtc = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);

            await RefreshOrderPaymentStatusAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<CustomerPaymentDetails?> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var payment = await _dbContext.CustomerPayments
            .AsNoTracking()
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (payment is null)
        {
            return null;
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == payment.CustomerId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var allocations = await (
                from a in _dbContext.CustomerPaymentAllocations.AsNoTracking()
                join i in _dbContext.Invoices.AsNoTracking() on a.InvoiceId equals i.Id
                where a.PaymentId == id
                orderby i.Date, i.Id
                select new CustomerPaymentAllocationDetails(
                    i.Id,
                    i.InvoiceNo,
                    i.Date,
                    i.Total,
                    a.Amount))
            .ToListAsync(cancellationToken);

        return new CustomerPaymentDetails(
            payment.Id,
            payment.PayNo,
            payment.CustomerId,
            customer,
            payment.Date,
            payment.Amount,
            payment.Method,
            payment.RefNo,
            payment.NextPaymentDate,
            payment.Remarks,
            payment.IsCancelled,
            payment.CancelledAtUtc,
            allocations);
    }

    public async Task<IPagedList<CustomerPaymentListRow>> SearchAsync(
        CustomerPaymentSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var payments =
            from p in _dbContext.CustomerPayments.AsNoTracking()
            join c in _dbContext.Customers.AsNoTracking() on p.CustomerId equals c.Id
            select new
            {
                p,
                CustomerName = c.Name
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var pattern = $"%{search}%";
            payments = payments.Where(x =>
                EF.Functions.ILike(x.p.PayNo, pattern)
                || EF.Functions.ILike(x.CustomerName, pattern)
                || (x.p.RefNo != null && EF.Functions.ILike(x.p.RefNo, pattern)));
        }

        if (query.CustomerId.HasValue)
        {
            payments = payments.Where(x => x.p.CustomerId == query.CustomerId.Value);
        }

        if (Enum.TryParse<PaymentMethod>(query.Method, ignoreCase: true, out var method))
        {
            payments = payments.Where(x => x.p.Method == method);
        }

        payments = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("payno", "asc") => payments.OrderBy(x => x.p.PayNo),
            ("payno", _) => payments.OrderByDescending(x => x.p.PayNo),
            ("customer", "asc") => payments.OrderBy(x => x.CustomerName).ThenByDescending(x => x.p.Id),
            ("customer", _) => payments.OrderByDescending(x => x.CustomerName).ThenByDescending(x => x.p.Id),
            ("amount", "asc") => payments.OrderBy(x => x.p.Amount).ThenByDescending(x => x.p.Id),
            ("amount", _) => payments.OrderByDescending(x => x.p.Amount).ThenByDescending(x => x.p.Id),
            ("date", "asc") => payments.OrderBy(x => x.p.Date).ThenBy(x => x.p.Id),
            _ => payments.OrderByDescending(x => x.p.Date).ThenByDescending(x => x.p.Id)
        };

        var page = await payments
            .Select(x => new
            {
                x.p.Id,
                x.p.PayNo,
                x.p.Date,
                x.CustomerName,
                x.p.Method,
                x.p.RefNo,
                x.p.Amount,
                x.p.IsCancelled,
                InvoiceCount = _dbContext.CustomerPaymentAllocations.Count(a => a.PaymentId == x.p.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new CustomerPaymentListRow(
                x.Id,
                x.PayNo,
                x.Date,
                x.CustomerName,
                x.Method.DisplayName(),
                x.RefNo,
                x.Amount,
                x.InvoiceCount,
                x.IsCancelled))
            .ToList();

        return PagedList<CustomerPaymentListRow>.FromPage(
            rows,
            page.PageIndex,
            page.PageSize,
            page.TotalCount);
    }

    public async Task<CustomerLedgerPage> GetLedgerAsync(
        CustomerLedgerQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.CustomerId <= 0)
        {
            throw new BusinessException("Select a customer to view the ledger.");
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Id == query.CustomerId)
            .Select(c => new { c.Id, c.Name, c.OpeningBalance })
            .FirstOrDefaultAsync(cancellationToken);

        if (customer is null)
        {
            throw new BusinessException("The customer was not found.");
        }

        var from = query.From?.Date;
        var to = query.To?.Date;
        if (from.HasValue && to.HasValue && from > to)
        {
            throw new BusinessException("The ledger start date cannot be after the end date.");
        }

        var invoiceQuery = _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.CustomerId == customer.Id && i.Status != InvoiceStatus.Cancelled);

        var paymentQuery = _dbContext.CustomerPayments
            .AsNoTracking()
            .Where(p => p.CustomerId == customer.Id && !p.IsCancelled);

        var openingInvoices = from.HasValue
            ? await invoiceQuery
                .Where(i => i.Date < from.Value)
                .SumAsync(i => (decimal?)i.Total, cancellationToken) ?? 0m
            : 0m;

        var openingPayments = from.HasValue
            ? await paymentQuery
                .Where(p => p.Date < from.Value)
                .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m
            : 0m;

        var openingBalance = decimal.Round(
            customer.OpeningBalance + openingInvoices - openingPayments,
            2);

        var invoices = await invoiceQuery
            .Where(i => (!from.HasValue || i.Date >= from.Value)
                        && (!to.HasValue || i.Date <= to.Value))
            .Select(i => new
            {
                i.Id,
                i.InvoiceNo,
                i.Date,
                i.Total,
                i.DueDate,
                DeliveryNo = _dbContext.Deliveries
                    .Where(d => d.Id == i.DeliveryId)
                    .Select(d => d.DeliveryNo)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var payments = await paymentQuery
            .Where(p => (!from.HasValue || p.Date >= from.Value)
                        && (!to.HasValue || p.Date <= to.Value))
            .Select(p => new
            {
                p.Id,
                p.PayNo,
                p.Date,
                p.Amount,
                p.Method,
                p.RefNo
            })
            .ToListAsync(cancellationToken);

        var entries = invoices
            .Select(i => new
            {
                Date = i.Date,
                SortKey = 0,
                Id = i.Id,
                Type = "Invoice",
                Reference = i.InvoiceNo,
                Description = BuildInvoiceDescription(i.DeliveryNo, i.DueDate),
                Debit = i.Total,
                Credit = 0m
            })
            .Concat(payments.Select(p => new
            {
                Date = p.Date,
                SortKey = 1,
                Id = p.Id,
                Type = "Payment",
                Reference = p.PayNo,
                Description = BuildPaymentDescription(p.Method, p.RefNo),
                Debit = 0m,
                Credit = p.Amount
            }))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.SortKey)
            .ThenBy(e => e.Id)
            .ToList();

        var balance = openingBalance;
        var rows = new List<CustomerLedgerRow>(entries.Count);

        foreach (var entry in entries)
        {
            balance = decimal.Round(balance + entry.Debit - entry.Credit, 2);
            rows.Add(new CustomerLedgerRow(
                entry.Date,
                entry.Type,
                entry.Reference,
                entry.Description,
                entry.Debit,
                entry.Credit,
                balance));
        }

        return new CustomerLedgerPage(
            customer.Id,
            customer.Name,
            from,
            to,
            openingBalance,
            rows,
            rows.Sum(r => r.Debit),
            rows.Sum(r => r.Credit),
            balance);
    }

    /// <summary>Sets the invoice to Paid, Partially paid or Unpaid from its paid amount.</summary>
    private async Task RefreshInvoiceStatusAsync(int invoiceId, CancellationToken cancellationToken)
    {
        await _dbContext.Invoices
            .Where(i => i.Id == invoiceId
                        && i.Status != InvoiceStatus.Cancelled
                        && i.PaidAmount >= i.Total)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(i => i.Status, InvoiceStatus.Paid),
                cancellationToken);

        await _dbContext.Invoices
            .Where(i => i.Id == invoiceId
                        && i.Status != InvoiceStatus.Cancelled
                        && i.PaidAmount > 0m
                        && i.PaidAmount < i.Total)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(i => i.Status, InvoiceStatus.Partial),
                cancellationToken);

        await _dbContext.Invoices
            .Where(i => i.Id == invoiceId
                        && i.Status != InvoiceStatus.Cancelled
                        && i.PaidAmount <= 0m)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(i => i.Status, InvoiceStatus.Unpaid),
                cancellationToken);
    }

    /// <summary>
    /// Moves an invoiced order to Paid when every active invoice of the order is paid, and back to
    /// Invoiced when a payment is cancelled.
    /// </summary>
    private async Task RefreshOrderPaymentStatusAsync(CancellationToken cancellationToken)
    {
        await _dbContext.SalesOrders
            .Where(s => s.Status == SalesOrderStatus.Invoiced
                        && _dbContext.Invoices.Any(i =>
                            i.SoId == s.Id && i.Status != InvoiceStatus.Cancelled)
                        && !_dbContext.Invoices.Any(i =>
                            i.SoId == s.Id
                            && i.Status != InvoiceStatus.Cancelled
                            && i.PaidAmount < i.Total))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.Status, SalesOrderStatus.Paid),
                cancellationToken);

        await _dbContext.SalesOrders
            .Where(s => s.Status == SalesOrderStatus.Paid
                        && _dbContext.Invoices.Any(i =>
                            i.SoId == s.Id
                            && i.Status != InvoiceStatus.Cancelled
                            && i.PaidAmount < i.Total))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.Status, SalesOrderStatus.Invoiced),
                cancellationToken);
    }

    private static string BuildInvoiceDescription(string? deliveryNo, DateTime dueDate)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(deliveryNo))
        {
            parts.Add($"Delivery {deliveryNo}");
        }

        parts.Add($"Due {dueDate:dd MMM yyyy}");

        return string.Join(" · ", parts);
    }

    private static string BuildPaymentDescription(PaymentMethod method, string? refNo)
    {
        var description = method.DisplayName();

        if (!string.IsNullOrWhiteSpace(refNo))
        {
            description += $" · {refNo}";
        }

        return description;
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
