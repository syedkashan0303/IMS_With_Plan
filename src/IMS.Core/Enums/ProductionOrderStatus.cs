namespace IMS.Core.Enums;

/// <summary>Lifecycle of a production order (plan §8.6).</summary>
public enum ProductionOrderStatus
{
    Planned = 1,
    Released = 2,
    InProgress = 3,
    Completed = 4,
    Cancelled = 5
}
