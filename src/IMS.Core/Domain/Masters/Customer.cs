using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Customer master. <see cref="CreditLimit"/> is checked when a sales order is confirmed and
/// <see cref="OpeningBalance"/> carries the receivable we had when the system went live.
/// </summary>
public class Customer : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public string? Address { get; set; }

    /// <summary>NTN / GST / sales tax registration number.</summary>
    public string? TaxNo { get; set; }

    public string Country { get; set; } = "Pakistan";

    public string CurrencyCode { get; set; } = "PKR";

    /// <summary>Days the customer is allowed before payment is due (0 = cash on delivery).</summary>
    public int PaymentTermsDays { get; set; }

    /// <summary>Maximum outstanding receivable allowed (0 = no credit).</summary>
    public decimal CreditLimit { get; set; }

    /// <summary>Opening receivable (positive = the customer owes us).</summary>
    public decimal OpeningBalance { get; set; }

    public bool IsActive { get; set; } = true;
}
