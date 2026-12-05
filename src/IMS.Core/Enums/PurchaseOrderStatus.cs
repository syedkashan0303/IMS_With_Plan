namespace IMS.Core.Enums;

/// <summary>Lifecycle of a purchase order (plan §8.4).</summary>
public enum PurchaseOrderStatus
{
    Draft = 1,
    Approved = 2,
    PartiallyReceived = 3,
    Received = 4,
    Closed = 5,
    Cancelled = 6
}
