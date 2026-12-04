namespace IMS.Core.Enums;

/// <summary>Friendly labels for <see cref="ItemType"/> (used by screens and reports).</summary>
public static class ItemTypeExtensions
{
    public static string ToDisplayName(this ItemType itemType) => itemType switch
    {
        ItemType.RawMaterial => "Raw material",
        ItemType.SemiFinished => "Semi finished",
        ItemType.Finished => "Finished",
        ItemType.Packaging => "Packaging",
        ItemType.Consumable => "Consumable",
        _ => itemType.ToString()
    };
}

/// <summary>Friendly labels for <see cref="WarehouseType"/>.</summary>
public static class WarehouseTypeExtensions
{
    public static string ToDisplayName(this WarehouseType warehouseType) => warehouseType switch
    {
        WarehouseType.RawMaterialStore => "Raw material store",
        WarehouseType.Wip => "Work in progress",
        WarehouseType.FinishedGoods => "Finished goods",
        WarehouseType.Scrap => "Scrap",
        _ => warehouseType.ToString()
    };
}
