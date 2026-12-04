namespace IMS.Core.Enums;

/// <summary>
/// Role of a warehouse in the stock flow.
/// </summary>
public enum WarehouseType
{
    RawMaterialStore = 1,
    Wip = 2,
    FinishedGoods = 3,
    Scrap = 4
}
