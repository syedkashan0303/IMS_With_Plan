using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Purchase;

/// <summary>
/// Goods receipt note (plan §5.4 and §8.4). This is the purchase bill: posting it is the only step
/// that increases stock, and <see cref="PaidAmount"/> tracks how much of it has been paid.
/// </summary>
public class GoodsReceipt : BaseEntity
{
    public string GrnNo { get; set; } = string.Empty;

    /// <summary>Null when the goods were received without a purchase order.</summary>
    public int? PoId { get; set; }

    public PurchaseOrder? Po { get; set; }

    public int SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    public int WarehouseId { get; set; }

    public Warehouse? Warehouse { get; set; }

    public DateTime ReceiptDate { get; set; }

    /// <summary>Supplier's own bill number, kept for reference (plan §8.4).</summary>
    public string? SupplierInvoiceNo { get; set; }

    /// <summary>Freight and other charges, allocated over the lines by value.</summary>
    public decimal OtherCharges { get; set; }

    public decimal SubTotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal Total { get; set; }

    /// <summary>Total in the receipt's currency (equals <see cref="Total"/> when CurrencyCode is PKR).</summary>
    public decimal TotalFc { get; set; }

    public TradeScope OrderScope { get; set; } = TradeScope.National;

    public string Country { get; set; } = "Pakistan";

    public string CurrencyCode { get; set; } = "PKR";

    public decimal PaidAmount { get; set; }

    public GoodsReceiptStatus Status { get; set; } = GoodsReceiptStatus.Draft;

    public string? Remarks { get; set; }

    public DateTime? PostedAtUtc { get; set; }

    public ICollection<GoodsReceiptLine> Lines { get; set; } = new List<GoodsReceiptLine>();

    public ICollection<GoodsReceiptExpense> Expenses { get; set; } = new List<GoodsReceiptExpense>();
}
