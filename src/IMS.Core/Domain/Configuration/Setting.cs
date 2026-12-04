using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Configuration;

/// <summary>
/// Key/value application setting (allow negative stock, tax defaults, company details, ...).
/// </summary>
public class Setting : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public string? Description { get; set; }
}
