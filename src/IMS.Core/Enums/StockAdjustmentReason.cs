namespace IMS.Core.Enums;

/// <summary>Why stock is being adjusted (plan §8.3).</summary>
public enum StockAdjustmentReason
{
    /// <summary>Stock was damaged and must be written off (decreases stock).</summary>
    Damaged = 1,

    /// <summary>A counting error was found (decreases stock).</summary>
    CountError = 2,

    /// <summary>Stock was stolen and must be written off (decreases stock).</summary>
    Theft = 3,

    /// <summary>Any other write-off (decreases stock).</summary>
    Other = 4,

    /// <summary>
    /// First entry of stock for an item. Instead of a separate opening stock screen this posts an
    /// <c>AdjustmentIn</c> movement and therefore increases stock.
    /// </summary>
    Opening = 5
}
