using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Inventory;

/// <summary>One item moved by a stock transfer.</summary>
public class StockTransferLine : BaseEntity
{
    public int TransferId { get; set; }

    public int ItemId { get; set; }

    public decimal QtyBase { get; set; }

    /// <summary>Average cost of the source warehouse, copied to both movements at posting time.</summary>
    public decimal UnitCost { get; set; }
}
