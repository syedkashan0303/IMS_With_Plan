namespace IMS.Core.Enums;

/// <summary>Lifecycle of an inventory document (plan §8.3: transfer Draft → Posted).</summary>
public enum StockDocumentStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}
