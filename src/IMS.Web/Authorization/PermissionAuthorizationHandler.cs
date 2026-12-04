using IMS.Core.Interfaces;
using IMS.Service.Security;
using Microsoft.AspNetCore.Authorization;

namespace IMS.Web.Authorization;

/// <summary>
/// Grants access when the signed-in user holds the required permission.
/// The check is always executed on the server; hiding menu items is only a convenience.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public PermissionAuthorizationHandler(IPermissionService permissionService, IWorkContext workContext)
    {
        _permissionService = permissionService;
        _workContext = workContext;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true || _workContext.UserId is not { } userId)
        {
            return;
        }

        if (await _permissionService.AuthorizeAsync(userId, requirement.Permission))
        {
            context.Succeed(requirement);
        }
    }
}
