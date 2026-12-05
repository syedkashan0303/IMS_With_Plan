using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Purchase;

/// <summary>One received item (plan §5.4).</summary>
public class GoodsReceiptLine : BaseEntity
{
    public int GrnId { get; set; }

    public GoodsReceipt? Grn { get; set; }

    /// <summary>The purchase order line this receipt fulfils, when the receipt was made from a PO.</summary>
    public int? PoLineId { get; set; }

    public PurchaseOrderLine? PoLine { get; set; }

    public int ItemId { get; set; }

    public Item? Item { get; set; }

    public int UomId { get; set; }

    public UnitOfMeasure? Uom { get; set; }

    public decimal Qty { get; set; }

    public decimal QtyBase { get; set; }

    /// <summary>Price per <see cref="UomId"/> before freight is added.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Price per base unit before freight is added.</summary>
    public decimal UnitCostBase { get; set; }

    /// <summary>Price per base unit after the freight/other-charge allocation.</summary>
    public decimal LandedUnitCost { get; set; }

    public decimal TaxPercent { get; set; }

    /// <summary>Qty × UnitPrice, excluding tax.</summary>
    public decimal LineTotal { get; set; }
}
