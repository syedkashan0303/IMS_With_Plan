using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Sales;

/// <summary>Amount of a customer payment applied to one invoice (plan §5.5).</summary>
public class CustomerPaymentAllocation : BaseEntity
{
    public int PaymentId { get; set; }

    public CustomerPayment? Payment { get; set; }

    public int InvoiceId { get; set; }

    public Invoice? Invoice { get; set; }

    public decimal Amount { get; set; }
}
