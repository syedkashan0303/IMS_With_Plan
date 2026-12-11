using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Masters;

/// <summary>
/// Supplier (vendor) master. <see cref="OpeningBalance"/> carries the payable we owed when the
/// system went live; stock and financial documents adjust it from there.
/// </summary>
public class Supplier : BaseEntity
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

    /// <summary>Days the supplier allows before payment is due (0 = cash on delivery).</summary>
    public int PaymentTermsDays { get; set; }

    /// <summary>Opening payable (positive = we owe the supplier).</summary>
    public decimal OpeningBalance { get; set; }

    public bool IsActive { get; set; } = true;
}
