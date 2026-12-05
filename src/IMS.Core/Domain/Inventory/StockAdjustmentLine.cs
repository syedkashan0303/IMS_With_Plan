using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Inventory;

/// <summary>One counted item of a stock adjustment.</summary>
public class StockAdjustmentLine : BaseEntity
{
    public int AdjustmentId { get; set; }

    public int ItemId { get; set; }

    public int WarehouseId { get; set; }

    public decimal SystemQty { get; set; }

    public decimal CountedQty { get; set; }

    /// <summary>Counted quantity minus the system quantity; may be negative.</summary>
    public decimal DiffQty { get; set; }

    /// <summary>Weighted average cost at the time of posting.</summary>
    public decimal UnitCost { get; set; }

    /// <summary>Absolute difference multiplied by <see cref="UnitCost"/>.</summary>
    public decimal Value { get; set; }
}
