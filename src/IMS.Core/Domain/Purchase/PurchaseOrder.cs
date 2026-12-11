using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Purchase;

/// <summary>
/// Purchase order header (plan §5.4 and §8.4). Lines are entered in their purchase UoM; the base
/// quantities are stored so receiving never depends on the item master changing later.
/// </summary>
public class PurchaseOrder : BaseEntity
{
    public string PoNo { get; set; } = string.Empty;

    public int SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    public DateTime OrderDate { get; set; }

    public DateTime? ExpectedDate { get; set; }

    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;

    public TradeScope OrderScope { get; set; } = TradeScope.National;

    public string Country { get; set; } = "Pakistan";

    public string CurrencyCode { get; set; } = "PKR";

    /// <summary>Sum of the line values in PKR, excluding tax.</summary>
    public decimal SubTotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal Total { get; set; }

    /// <summary>Subtotal in the order's currency (equals <see cref="SubTotal"/> when CurrencyCode is PKR).</summary>
    public decimal SubTotalFc { get; set; }

    /// <summary>Tax total in the order's currency (equals <see cref="TaxTotal"/> when CurrencyCode is PKR).</summary>
    public decimal TaxTotalFc { get; set; }

    /// <summary>Total in the order's currency (equals <see cref="Total"/> when CurrencyCode is PKR).</summary>
    public decimal TotalFc { get; set; }

    public string? Remarks { get; set; }

    public int? ApprovedByUserId { get; set; }

    public DateTime? ApprovedAtUtc { get; set; }

    public ICollection<PurchaseOrderLine> Lines { get; set; } = new List<PurchaseOrderLine>();
}
