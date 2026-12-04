namespace IMS.Core.Enums;

/// <summary>
/// Kind of stock an item represents (raw material, finished button, packaging...).
/// </summary>
public enum ItemType
{
    RawMaterial = 1,
    SemiFinished = 2,
    Finished = 3,
    Packaging = 4,
    Consumable = 5
}
