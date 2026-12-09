namespace IMS.Core.Enums;

/// <summary>Lifecycle of a sales order (plan §8.5).</summary>
public enum SalesOrderStatus
{
    Draft = 1,
    Confirmed = 2,
    PartiallyDelivered = 3,
    Delivered = 4,
    Invoiced = 5,
    Paid = 6,
    Cancelled = 7
}
