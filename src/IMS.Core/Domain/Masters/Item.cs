using IMS.Core.Domain.Common;
using IMS.Core.Enums;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Stock item (button, resin, carton...). Stock is always kept in <see cref="BaseUomId"/>;
/// the purchase and sales units only drive document entry.
/// </summary>
public class Item : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public ItemType ItemType { get; set; } = ItemType.Finished;

    public int? CategoryId { get; set; }

    public ItemCategory? Category { get; set; }

    public int BaseUomId { get; set; }

    public UnitOfMeasure? BaseUom { get; set; }

    public int? PurchaseUomId { get; set; }

    public UnitOfMeasure? PurchaseUom { get; set; }

    public int? SalesUomId { get; set; }

    public UnitOfMeasure? SalesUom { get; set; }

    public string? Size { get; set; }

    public string? Color { get; set; }

    public string? Material { get; set; }

    public int? Holes { get; set; }

    public decimal ReorderLevel { get; set; }

    public decimal ReorderQty { get; set; }

    public decimal StandardCost { get; set; }

    public decimal SalePrice { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<ItemUom> UomConversions { get; set; } = new List<ItemUom>();
}
