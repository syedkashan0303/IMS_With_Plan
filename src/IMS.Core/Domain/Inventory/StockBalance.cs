using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Inventory;

/// <summary>
/// Current stock summary for one item in one warehouse (plan §5.3). It is maintained inside the same
/// transaction as the ledger row that changed it. One row exists per item and warehouse; the unique
/// index and the optimistic concurrency <see cref="Version"/> protect it from parallel postings.
/// </summary>
public class StockBalance : BaseEntity
{
    public int ItemId { get; set; }

    public int WarehouseId { get; set; }

    public decimal QtyOnHand { get; set; }

    /// <summary>Weighted average cost per base unit; unchanged by stock out movements.</summary>
    public decimal AvgCost { get; set; }

    /// <summary>Optimistic concurrency token, incremented by every posting.</summary>
    public int Version { get; set; }
}
