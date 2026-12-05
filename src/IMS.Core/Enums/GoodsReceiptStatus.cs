namespace IMS.Core.Enums;

/// <summary>
/// Lifecycle of a goods receipt note (plan §8.4). Only a posted receipt moves stock; cancelling a
/// posted receipt reverses its movements.
/// </summary>
public enum GoodsReceiptStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}
