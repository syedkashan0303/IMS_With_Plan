using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Purchase;

/// <summary>Amount of a supplier payment applied to one goods receipt (plan §5.4).</summary>
public class SupplierPaymentAllocation : BaseEntity
{
    public int PaymentId { get; set; }

    public SupplierPayment? Payment { get; set; }

    public int GrnId { get; set; }

    public GoodsReceipt? Grn { get; set; }

    public decimal Amount { get; set; }
}
