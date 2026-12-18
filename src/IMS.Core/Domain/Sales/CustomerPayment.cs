using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Sales;

/// <summary>Payment received from a customer, allocated over invoices (plan §5.5 and §8.5).</summary>
public class CustomerPayment : BaseEntity
{
    public string PayNo { get; set; } = string.Empty;

    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }

    public DateTime Date { get; set; }

    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    /// <summary>Cheque number, bank reference or transfer id.</summary>
    public string? RefNo { get; set; }

    /// <summary>Optional promised date for the next installment when this is a partial payment.</summary>
    public DateTime? NextPaymentDate { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Cancelled payments stay in the ledger history but no longer reduce the receivable.</summary>
    public bool IsCancelled { get; set; }

    public DateTime? CancelledAtUtc { get; set; }

    public ICollection<CustomerPaymentAllocation> Allocations { get; set; } =
        new List<CustomerPaymentAllocation>();
}
