using Microsoft.AspNetCore.Authorization;

namespace IMS.Web.Authorization;

/// <summary>
/// Declarative permission check for controllers and actions:
/// <c>[HasPermission(PermissionNames.UsersManage)]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute : AuthorizeAttribute
{
    public HasPermissionAttribute(string permission)
    {
        Permission = permission;
        Policy = PermissionPolicyProvider.PolicyPrefix + permission;
    }

    public string Permission { get; }
}
