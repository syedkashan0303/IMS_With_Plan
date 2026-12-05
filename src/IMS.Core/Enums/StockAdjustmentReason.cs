namespace IMS.Core.Enums;

/// <summary>Why a physical count differs from the system quantity (plan §8.3).</summary>
public enum StockAdjustmentReason
{
    Damaged = 1,
    CountError = 2,
    Theft = 3,
    Other = 4
}
