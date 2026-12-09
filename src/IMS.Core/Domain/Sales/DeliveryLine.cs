using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Sales;

/// <summary>One delivered item (plan §5.5). The price and tax are copied from the sales order line.</summary>
public class DeliveryLine : BaseEntity
{
    public int DeliveryId { get; set; }

    public Delivery? Delivery { get; set; }

    public int SoLineId { get; set; }

    public SalesOrderLine? SoLine { get; set; }

    public int ItemId { get; set; }

    public Item? Item { get; set; }

    public int UomId { get; set; }

    public UnitOfMeasure? Uom { get; set; }

    public decimal Qty { get; set; }

    public decimal QtyBase { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal DiscountPercent { get; set; }

    public decimal TaxPercent { get; set; }

    /// <summary>Qty × price after discount, excluding tax.</summary>
    public decimal LineTotal { get; set; }

    /// <summary>Weighted average cost per base unit at the moment the delivery was posted.</summary>
    public decimal CostAtSale { get; set; }

    /// <summary><see cref="CostAtSale"/> × <see cref="QtyBase"/>.</summary>
    public decimal LineCost { get; set; }
}
