using IMS.Core.Domain.Common;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Inventory;

/// <summary>
/// Header of a physical count adjustment (plan §5.3 and §8.3). Posting creates one ledger movement per
/// line that differs from the system quantity; the header keeps the reason for the audit trail.
/// </summary>
public class StockAdjustment : BaseEntity
{
    public string AdjustmentNo { get; set; } = string.Empty;

    public DateTime Date { get; set; }

    public int WarehouseId { get; set; }

    public StockAdjustmentReason Reason { get; set; }

    public StockDocumentStatus Status { get; set; } = StockDocumentStatus.Posted;

    /// <summary>Absolute value of all differences at the current weighted average cost.</summary>
    public decimal TotalValue { get; set; }

    public string? Remarks { get; set; }

    public ICollection<StockAdjustmentLine> Lines { get; set; } = new List<StockAdjustmentLine>();
}
