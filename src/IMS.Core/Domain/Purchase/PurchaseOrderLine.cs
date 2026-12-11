using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Purchase;

/// <summary>One item of a purchase order (plan §5.4).</summary>
public class PurchaseOrderLine : BaseEntity
{
    public int PoId { get; set; }

    public PurchaseOrder? Po { get; set; }

    public int ItemId { get; set; }

    public Item? Item { get; set; }

    /// <summary>Unit the quantity was entered in (for example Gross).</summary>
    public int UomId { get; set; }

    public UnitOfMeasure? Uom { get; set; }

    /// <summary>Ordered quantity in <see cref="UomId"/>.</summary>
    public decimal Qty { get; set; }

    /// <summary>Ordered quantity in the item base unit.</summary>
    public decimal QtyBase { get; set; }

    /// <summary>Price per <see cref="UomId"/> in PKR (not per base unit).</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Price per <see cref="UomId"/> in the order's currency (equals <see cref="UnitPrice"/> when PKR).</summary>
    public decimal UnitPriceFc { get; set; }

    public decimal TaxPercent { get; set; }

    /// <summary>Qty × UnitPrice in PKR, excluding tax.</summary>
    public decimal LineTotal { get; set; }

    /// <summary>Qty × UnitPriceFc in the order's currency, excluding tax.</summary>
    public decimal LineTotalFc { get; set; }

    /// <summary>How much of <see cref="QtyBase"/> has already been received.</summary>
    public decimal ReceivedQtyBase { get; set; }
}
