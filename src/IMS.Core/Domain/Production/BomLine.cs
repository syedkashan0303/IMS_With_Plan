using IMS.Core.Domain.Common;
using IMS.Core.Domain.Masters;

namespace IMS.Core.Domain.Production;

/// <summary>One component line in a <see cref="BillOfMaterials"/> (plan §5.6).</summary>
public class BomLine : BaseEntity
{
    public int BomId { get; set; }

    public BillOfMaterials? Bom { get; set; }

    public int ComponentItemId { get; set; }

    public Item? ComponentItem { get; set; }

    /// <summary>Required component quantity in its base unit for <see cref="BillOfMaterials.OutputQtyBase"/>.</summary>
    public decimal QtyBase { get; set; }

    /// <summary>Expected process wastage percentage (0–100).</summary>
    public decimal ScrapPercent { get; set; }

    public string? Remarks { get; set; }
}
