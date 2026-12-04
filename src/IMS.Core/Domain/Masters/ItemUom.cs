using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Conversion of one unit into the item base unit. Example for "Blank Button 24L":
/// Pcs = 1, Dozen = 12, Gross = 144.
/// </summary>
public class ItemUom : BaseEntity
{
    public int ItemId { get; set; }

    public Item? Item { get; set; }

    public int UomId { get; set; }

    public UnitOfMeasure? Uom { get; set; }

    public decimal FactorToBase { get; set; } = 1m;
}
