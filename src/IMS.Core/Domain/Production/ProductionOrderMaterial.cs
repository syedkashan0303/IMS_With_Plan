using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Production;

/// <summary>
/// Snapshot of a material requirement for a <see cref="ProductionOrder"/>, plus actual issued/returned
/// quantities and costs (plan §5.6 and §8.6).
/// </summary>
public class ProductionOrderMaterial : BaseEntity
{
    public int ProdOrderId { get; set; }

    public ProductionOrder? ProdOrder { get; set; }

    public int ItemId { get; set; }

    public Item? Item { get; set; }

    public decimal RequiredQtyBase { get; set; }

    public decimal IssuedQtyBase { get; set; }

    public decimal ReturnedQtyBase { get; set; }

    public decimal IssuedCost { get; set; }

    public decimal ReturnedCost { get; set; }
}
