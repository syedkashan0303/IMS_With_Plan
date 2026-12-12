using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Purchase;

/// <summary>Payment made to a supplier, allocated over goods receipts (plan §5.4 and §8.4).</summary>
public class SupplierPayment : BaseEntity
{
    public string PayNo { get; set; } = string.Empty;

    public int SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    /// <summary>Parent PO payable when this installment belongs to a purchase order payment.</summary>
    public int? PoPaymentId { get; set; }

    public PurchaseOrderPayment? PoPayment { get; set; }

    public DateTime Date { get; set; }

    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    /// <summary>Cheque number, bank reference or transfer id.</summary>
    public string? RefNo { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Cancelled payments stay in the ledger history but no longer reduce the payable.</summary>
    public bool IsCancelled { get; set; }

    public DateTime? CancelledAtUtc { get; set; }

    public ICollection<SupplierPaymentAllocation> Allocations { get; set; } =
        new List<SupplierPaymentAllocation>();
}
