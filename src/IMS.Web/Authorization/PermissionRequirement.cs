using Microsoft.AspNetCore.Authorization;

namespace IMS.Web.Authorization;

/// <summary>
/// Requires the signed-in user to hold the given permission (granted through any of their roles).
/// </summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permission)
    {
        Permission = permission;
    }

    public string Permission { get; }
}
