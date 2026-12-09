namespace IMS.Core.Enums;

/// <summary>Payment state of a customer invoice (plan §5.5 and §8.5).</summary>
public enum InvoiceStatus
{
    Unpaid = 1,
    Partial = 2,
    Paid = 3,
    Cancelled = 4
}
