using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Sales;

/// <summary>One billed item (plan §5.5). <see cref="CostAtSale"/> is copied from the delivery.</summary>
public class InvoiceLine : BaseEntity
{
    public int InvoiceId { get; set; }

    public Invoice? Invoice { get; set; }

    public int DeliveryLineId { get; set; }

    public DeliveryLine? DeliveryLine { get; set; }

    public int ItemId { get; set; }

    public Item? Item { get; set; }

    public int UomId { get; set; }

    public UnitOfMeasure? Uom { get; set; }

    public decimal Qty { get; set; }

    public decimal QtyBase { get; set; }

    /// <summary>Price per <see cref="UomId"/> in PKR.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Price per <see cref="UomId"/> in the order's currency.</summary>
    public decimal UnitPriceFc { get; set; }

    public decimal TaxPercent { get; set; }

    /// <summary>Line total in PKR after discount, excluding tax.</summary>
    public decimal LineTotal { get; set; }

    /// <summary>Line total in the order's currency after discount, excluding tax.</summary>
    public decimal LineTotalFc { get; set; }

    public decimal CostAtSale { get; set; }

    public decimal LineCost { get; set; }
}
