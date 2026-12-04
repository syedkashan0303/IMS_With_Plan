using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Security;

/// <summary>
/// Catalog of permissions known to the application. The actual grants live on role claims
/// (Identity role claims table), this table drives the permission tree in the UI.
/// </summary>
public class Permission : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Module { get; set; } = string.Empty;

    public int SortOrder { get; set; }
}
