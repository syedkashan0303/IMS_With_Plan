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

public sealed record SupplierOutstandingGrn(
    int GrnId,
    string GrnNo,
    DateTime ReceiptDate,
    string? PoNo,
    string? SupplierInvoiceNo,
    decimal Total,
    decimal PaidAmount,
    decimal Outstanding,
    DateTime DueDate);

public sealed record SupplierPaymentAllocationInput(int GrnId, decimal Amount);

public sealed record SupplierPaymentResult(int Id, string PayNo, decimal Amount);

public sealed record SupplierPaymentAllocationDetails(
    int GrnId,
    string GrnNo,
    DateTime ReceiptDate,
    decimal GrnTotal,
    decimal Amount);

public sealed record SupplierPaymentDetails(
    int Id,
    string PayNo,
    int SupplierId,
    string Supplier,
    DateTime Date,
    decimal Amount,
    PaymentMethod Method,
    string? RefNo,
    string? Remarks,
    bool IsCancelled,
    DateTime? CancelledAtUtc,
    IReadOnlyList<SupplierPaymentAllocationDetails> Allocations);

public sealed record SupplierPaymentListRow(
    int Id,
    string PayNo,
    DateTime Date,
    string Supplier,
    string Method,
    string? RefNo,
    decimal Amount,
    int GrnCount,
    bool IsCancelled);

public sealed class SupplierPaymentSearchQuery
{
    public string? Search { get; set; }

    public int? SupplierId { get; set; }

    public string? Method { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public sealed class SupplierLedgerQuery
{
    public int SupplierId { get; set; }

    public DateTime? From { get; set; }

    public DateTime? To { get; set; }
}

public sealed record SupplierLedgerRow(
    DateTime Date,
    string Type,
    string Reference,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal Balance);

public sealed record SupplierLedgerPage(
    int SupplierId,
    string Supplier,
    DateTime? From,
    DateTime? To,
    decimal OpeningBalance,
    IReadOnlyList<SupplierLedgerRow> Rows,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);

public interface ISupplierPaymentService
{
    Task<IReadOnlyList<SupplierOutstandingGrn>> GetOutstandingGrnsAsync(
        int supplierId,
        CancellationToken cancellationToken = default);

    Task<SupplierPaymentResult> CreateAsync(
        int supplierId,
        DateTime date,
        decimal amount,
        PaymentMethod method,
        string? refNo,
        string? remarks,
        IReadOnlyList<SupplierPaymentAllocationInput> allocations,
        CancellationToken cancellationToken = default);

    Task CancelAsync(int id, CancellationToken cancellationToken = default);

    Task<SupplierPaymentDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<SupplierPaymentListRow>> SearchAsync(
        SupplierPaymentSearchQuery query,
        CancellationToken cancellationToken = default);

    Task<SupplierLedgerPage> GetLedgerAsync(
        SupplierLedgerQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Supplier payments (plan §8.4): a payment is allocated over posted goods receipts, which are the
/// purchase bill in the MVP. A payment must be fully allocated, can only pay outstanding amounts,
/// and cancelling it reverses both the allocations and the receipts' paid amount.
/// </summary>
public class SupplierPaymentService : ISupplierPaymentService
{
    private readonly AppDbContext _dbContext;
    private readonly IDocumentSequenceService _documentSequence;

    public SupplierPaymentService(AppDbContext dbContext, IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _documentSequence = documentSequence;
    }

    public async Task<IReadOnlyList<SupplierOutstandingGrn>> GetOutstandingGrnsAsync(
        int supplierId,
        CancellationToken cancellationToken = default)
    {
        if (supplierId <= 0)
        {
            return Array.Empty<SupplierOutstandingGrn>();
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == supplierId)
            .Select(s => new { s.Id, s.PaymentTermsDays })
            .FirstOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return Array.Empty<SupplierOutstandingGrn>();
        }

        var receipts = await _dbContext.GoodsReceipts
            .AsNoTracking()
            .Where(g => g.SupplierId == supplierId
                        && g.Status == GoodsReceiptStatus.Posted
                        && g.Total > g.PaidAmount)
            .OrderBy(g => g.ReceiptDate)
            .ThenBy(g => g.Id)
            .Select(g => new
            {
                g.Id,
                g.GrnNo,
                g.ReceiptDate,
                g.SupplierInvoiceNo,
                g.Total,
                g.PaidAmount,
                PoNo = _dbContext.PurchaseOrders
                    .Where(p => p.Id == g.PoId)
                    .Select(p => p.PoNo)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        return receipts
            .Select(g => new SupplierOutstandingGrn(
                g.Id,
                g.GrnNo,
                g.ReceiptDate,
                g.PoNo,
                g.SupplierInvoiceNo,
                g.Total,
                g.PaidAmount,
                decimal.Round(g.Total - g.PaidAmount, 2),
                g.ReceiptDate.AddDays(supplier.PaymentTermsDays)))
            .ToList();
    }

    public async Task<SupplierPaymentResult> CreateAsync(
        int supplierId,
        DateTime date,
        decimal amount,
        PaymentMethod method,
        string? refNo,
        string? remarks,
        IReadOnlyList<SupplierPaymentAllocationInput> allocations,
        CancellationToken cancellationToken = default)
    {
        if (supplierId <= 0)
        {
            throw new BusinessException("Select a supplier.");
        }

        if (date == default)
        {
            date = DateTime.Today;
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
            throw new BusinessException("Allocate the payment to at least one goods receipt.");
        }

        var grouped = allocations
            .Where(a => a.GrnId > 0)
            .GroupBy(a => a.GrnId)
            .Select(g => new SupplierPaymentAllocationInput(g.Key, decimal.Round(g.Sum(a => a.Amount), 2)))
            .Where(a => a.Amount > 0m)
            .ToList();

        if (grouped.Count == 0)
        {
            throw new BusinessException("Allocate the payment to at least one goods receipt.");
        }

        var allocated = grouped.Sum(a => a.Amount);
        if (allocated != amount)
        {
            throw new BusinessException(
                $"The allocated amount {allocated:0.00} must equal the payment amount {amount:0.00}.");
        }

        var supplierExists = await _dbContext.Suppliers
            .AnyAsync(s => s.Id == supplierId, cancellationToken);

        if (!supplierExists)
        {
            throw new BusinessException("The supplier was not found.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var grnIds = grouped.Select(a => a.GrnId).ToList();
            var receipts = await _dbContext.GoodsReceipts
                .Where(g => grnIds.Contains(g.Id))
                .ToDictionaryAsync(g => g.Id, cancellationToken);

            foreach (var allocation in grouped)
            {
                if (!receipts.TryGetValue(allocation.GrnId, out var receipt))
                {
                    throw new BusinessException("One of the selected goods receipts was not found.");
                }

                if (receipt.SupplierId != supplierId)
                {
                    throw new BusinessException(
                        "A payment can only be allocated to goods receipts of the same supplier.");
                }

                if (receipt.Status != GoodsReceiptStatus.Posted)
                {
                    throw new BusinessException(
                        $"Goods receipt {receipt.GrnNo} is not posted and cannot be paid.");
                }

                var outstanding = decimal.Round(receipt.Total - receipt.PaidAmount, 2);
                if (allocation.Amount > outstanding)
                {
                    throw new BusinessException(
                        $"The allocation for {receipt.GrnNo} exceeds its outstanding amount of {outstanding:0.00}.");
                }
            }

            var payNo = await _documentSequence.NextAsync(
                DocumentTypes.Payment,
                DocumentTypes.Payment,
                date,
                cancellationToken);

            var payment = new SupplierPayment
            {
                PayNo = payNo,
                SupplierId = supplierId,
                Date = date.Date,
                Amount = amount,
                Method = method,
                RefNo = Trim(refNo, 50),
                Remarks = Trim(remarks, 500)
            };

            foreach (var allocation in grouped)
            {
                // Update the paid amount atomically and only while the outstanding balance is still
                // enough, so two users paying the same receipt cannot overpay it.
                var updated = await _dbContext.GoodsReceipts
                    .Where(g => g.Id == allocation.GrnId
                                && g.Status == GoodsReceiptStatus.Posted
                                && g.Total - g.PaidAmount >= allocation.Amount)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            g => g.PaidAmount,
                            g => g.PaidAmount + allocation.Amount),
                        cancellationToken);

                if (updated != 1)
                {
                    throw new BusinessException(
                        "A goods receipt balance changed while saving the payment. Reload the page and try again.");
                }

                payment.Allocations.Add(new SupplierPaymentAllocation
                {
                    GrnId = allocation.GrnId,
                    Amount = allocation.Amount
                });
            }

            _dbContext.SupplierPayments.Add(payment);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new SupplierPaymentResult(payment.Id, payment.PayNo, payment.Amount);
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
            var payment = await _dbContext.SupplierPayments
                .Include(p => p.Allocations)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (payment is null)
            {
                throw new BusinessException("The supplier payment was not found.");
            }

            if (payment.IsCancelled)
            {
                throw new BusinessException("This supplier payment is already cancelled.");
            }

            foreach (var allocation in payment.Allocations)
            {
                var updated = await _dbContext.GoodsReceipts
                    .Where(g => g.Id == allocation.GrnId && g.PaidAmount >= allocation.Amount)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            g => g.PaidAmount,
                            g => g.PaidAmount - allocation.Amount),
                        cancellationToken);

                if (updated != 1)
                {
                    throw new BusinessException(
                        "A goods receipt balance was changed by another user. Reload the page and try again.");
                }
            }

            payment.IsCancelled = true;
            payment.CancelledAtUtc = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<SupplierPaymentDetails?> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var payment = await _dbContext.SupplierPayments
            .AsNoTracking()
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (payment is null)
        {
            return null;
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == payment.SupplierId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var allocations = await (
                from a in _dbContext.SupplierPaymentAllocations.AsNoTracking()
                join g in _dbContext.GoodsReceipts.AsNoTracking() on a.GrnId equals g.Id
                where a.PaymentId == id
                orderby g.ReceiptDate, g.Id
                select new SupplierPaymentAllocationDetails(
                    g.Id,
                    g.GrnNo,
                    g.ReceiptDate,
                    g.Total,
                    a.Amount))
            .ToListAsync(cancellationToken);

        return new SupplierPaymentDetails(
            payment.Id,
            payment.PayNo,
            payment.SupplierId,
            supplier,
            payment.Date,
            payment.Amount,
            payment.Method,
            payment.RefNo,
            payment.Remarks,
            payment.IsCancelled,
            payment.CancelledAtUtc,
            allocations);
    }

    public async Task<IPagedList<SupplierPaymentListRow>> SearchAsync(
        SupplierPaymentSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var payments =
            from p in _dbContext.SupplierPayments.AsNoTracking()
            join s in _dbContext.Suppliers.AsNoTracking() on p.SupplierId equals s.Id
            select new
            {
                p,
                SupplierName = s.Name
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            payments = payments.Where(x =>
                x.p.PayNo.Contains(search)
                || x.SupplierName.Contains(search)
                || (x.p.RefNo != null && x.p.RefNo.Contains(search)));
        }

        if (query.SupplierId.HasValue)
        {
            payments = payments.Where(x => x.p.SupplierId == query.SupplierId.Value);
        }

        if (Enum.TryParse<PaymentMethod>(query.Method, ignoreCase: true, out var method))
        {
            payments = payments.Where(x => x.p.Method == method);
        }

        payments = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("payno", "asc") => payments.OrderBy(x => x.p.PayNo),
            ("payno", _) => payments.OrderByDescending(x => x.p.PayNo),
            ("supplier", "asc") => payments.OrderBy(x => x.SupplierName).ThenByDescending(x => x.p.Id),
            ("supplier", _) => payments.OrderByDescending(x => x.SupplierName).ThenByDescending(x => x.p.Id),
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
                x.SupplierName,
                x.p.Method,
                x.p.RefNo,
                x.p.Amount,
                x.p.IsCancelled,
                GrnCount = _dbContext.SupplierPaymentAllocations.Count(a => a.PaymentId == x.p.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new SupplierPaymentListRow(
                x.Id,
                x.PayNo,
                x.Date,
                x.SupplierName,
                x.Method.DisplayName(),
                x.RefNo,
                x.Amount,
                x.GrnCount,
                x.IsCancelled))
            .ToList();

        return PagedList<SupplierPaymentListRow>.FromPage(
            rows,
            page.PageIndex,
            page.PageSize,
            page.TotalCount);
    }

    public async Task<SupplierLedgerPage> GetLedgerAsync(
        SupplierLedgerQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.SupplierId <= 0)
        {
            throw new BusinessException("Select a supplier to view the ledger.");
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == query.SupplierId)
            .Select(s => new { s.Id, s.Name, s.OpeningBalance })
            .FirstOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            throw new BusinessException("The supplier was not found.");
        }

        var from = query.From?.Date;
        var to = query.To?.Date;
        if (from.HasValue && to.HasValue && from > to)
        {
            throw new BusinessException("The ledger start date cannot be after the end date.");
        }

        var receiptQuery = _dbContext.GoodsReceipts
            .AsNoTracking()
            .Where(g => g.SupplierId == supplier.Id && g.Status == GoodsReceiptStatus.Posted);

        var paymentQuery = _dbContext.SupplierPayments
            .AsNoTracking()
            .Where(p => p.SupplierId == supplier.Id && !p.IsCancelled);

        var openingReceipts = from.HasValue
            ? await receiptQuery
                .Where(g => g.ReceiptDate < from.Value)
                .SumAsync(g => (decimal?)g.Total, cancellationToken) ?? 0m
            : 0m;

        var openingPayments = from.HasValue
            ? await paymentQuery
                .Where(p => p.Date < from.Value)
                .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m
            : 0m;

        var openingBalance = decimal.Round(
            supplier.OpeningBalance + openingReceipts - openingPayments,
            2);

        var receipts = await receiptQuery
            .Where(g => (!from.HasValue || g.ReceiptDate >= from.Value)
                        && (!to.HasValue || g.ReceiptDate <= to.Value))
            .Select(g => new
            {
                g.Id,
                g.GrnNo,
                g.ReceiptDate,
                g.Total,
                g.SupplierInvoiceNo,
                PoNo = _dbContext.PurchaseOrders
                    .Where(p => p.Id == g.PoId)
                    .Select(p => p.PoNo)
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

        var entries = receipts
            .Select(g => new
            {
                Date = g.ReceiptDate,
                SortKey = 0,
                Id = g.Id,
                Type = "Purchase",
                Reference = g.GrnNo,
                Description = BuildReceiptDescription(g.PoNo, g.SupplierInvoiceNo),
                Debit = 0m,
                Credit = g.Total
            })
            .Concat(payments.Select(p => new
            {
                Date = p.Date,
                SortKey = 1,
                Id = p.Id,
                Type = "Payment",
                Reference = p.PayNo,
                Description = BuildPaymentDescription(p.Method, p.RefNo),
                Debit = p.Amount,
                Credit = 0m
            }))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.SortKey)
            .ThenBy(e => e.Id)
            .ToList();

        var balance = openingBalance;
        var rows = new List<SupplierLedgerRow>(entries.Count);

        foreach (var entry in entries)
        {
            balance = decimal.Round(balance + entry.Credit - entry.Debit, 2);
            rows.Add(new SupplierLedgerRow(
                entry.Date,
                entry.Type,
                entry.Reference,
                entry.Description,
                entry.Debit,
                entry.Credit,
                balance));
        }

        return new SupplierLedgerPage(
            supplier.Id,
            supplier.Name,
            from,
            to,
            openingBalance,
            rows,
            rows.Sum(r => r.Debit),
            rows.Sum(r => r.Credit),
            balance);
    }

    private static string BuildReceiptDescription(string? poNo, string? supplierInvoiceNo)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(poNo))
        {
            parts.Add($"PO {poNo}");
        }

        if (!string.IsNullOrWhiteSpace(supplierInvoiceNo))
        {
            parts.Add($"Bill {supplierInvoiceNo}");
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : "Goods receipt";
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
