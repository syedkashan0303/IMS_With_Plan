using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Production;

/// <summary>
/// Bill of materials header (plan §5.6 and §8.6). Defines the batch recipe for a finished or
/// semi-finished item; only one version per item is active at a time.
/// </summary>
public class BillOfMaterials : BaseEntity
{
    public string BomCode { get; set; } = string.Empty;

    public int FinishedItemId { get; set; }

    public Item? FinishedItem { get; set; }

    public int Version { get; set; } = 1;

    /// <summary>Batch output quantity in the finished item's base unit (for example 1000 Pcs).</summary>
    public decimal OutputQtyBase { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime EffectiveFrom { get; set; } = DateTime.Today;

    public string? Notes { get; set; }

    public ICollection<BomLine> Lines { get; set; } = new List<BomLine>();
}
