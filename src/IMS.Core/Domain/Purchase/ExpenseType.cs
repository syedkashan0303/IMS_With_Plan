using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Purchase;

/// <summary>Master list of purchase/GRN expense categories (Freight, Customs Duty, Clearing, etc.).</summary>
public class ExpenseType : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
}
