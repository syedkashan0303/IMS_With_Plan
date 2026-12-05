using IMS.Core.Domain.Common;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Inventory;

/// <summary>
/// One row of the stock ledger. The ledger is append-only: entries are never updated or deleted
/// (plan §5.3 and §6.1). A mistake is corrected with an opposite movement, never by editing history.
/// The long key supports a large number of movements over the life of the system.
/// </summary>
public class StockMovement : IAuditable
{
    public long Id { get; set; }

    /// <summary>Business date of the original transaction (stored as a date, not a timestamp).</summary>
    public DateTime MovementDate { get; set; }

    public int ItemId { get; set; }

    public int WarehouseId { get; set; }

    public MovementType MovementType { get; set; }

    /// <summary>Base unit quantity. Stock in is positive, stock out is negative.</summary>
    public decimal QtyBase { get; set; }

    /// <summary>Cost per base unit used for this movement (weighted average for stock out).</summary>
    public decimal UnitCost { get; set; }

    /// <summary>Source document type, for example <c>GRN</c>, <c>Delivery</c> or <c>OpeningStock</c>.</summary>
    public string ReferenceType { get; set; } = string.Empty;

    /// <summary>Source document identifier; 0 when the movement has no document (opening stock).</summary>
    public int ReferenceId { get; set; }

    /// <summary>Human readable document number, for example <c>GRN-2026-0015</c>.</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    public string? Remarks { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public int? CreatedByUserId { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UpdatedByUserId { get; set; }
}
