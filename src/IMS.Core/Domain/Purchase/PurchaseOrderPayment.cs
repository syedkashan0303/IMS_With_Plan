using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Purchase;

/// <summary>
/// Parent payable record created automatically when a purchase order is placed.
/// Tracks the PO bill total (order amount + supplier-side GRN extra expenses) and
/// aggregates child <see cref="SupplierPayment"/> partial payment installments.
/// </summary>
public class PurchaseOrderPayment : BaseEntity
{
    public int PoId { get; set; }

    public PurchaseOrder? Po { get; set; }

    public int SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    public decimal OrderAmount { get; set; }

    public decimal SupplierExpenseAmount { get; set; }

    public decimal TotalAmount { get; set; }

    public decimal PaidAmount { get; set; }

    public SupplierPaymentStatus Status { get; set; } = SupplierPaymentStatus.Pending;

    public string? Remarks { get; set; }

    public ICollection<SupplierPayment> Installments { get; set; } = new List<SupplierPayment>();
}
