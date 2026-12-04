using IMS.Core.Constants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace IMS.Web.Filters;

/// <summary>
/// When the signed-in user must change the password, every request is redirected to the change password page.
/// The flag is carried in the authentication cookie and removed when the password is changed.
/// </summary>
public sealed class MustChangePasswordFilter : IAsyncActionFilter
{
    private static readonly string[] AllowedActions = { "ChangePassword", "Logout", "AccessDenied", "Login" };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;

        var mustChange = user.Identity?.IsAuthenticated == true
                         && user.HasClaim(ImsClaimTypes.MustChangePassword, "true");

        if (mustChange)
        {
            var controller = context.RouteData.Values["controller"]?.ToString();
            var action = context.RouteData.Values["action"]?.ToString();

            if (!string.Equals(controller, "Account", StringComparison.OrdinalIgnoreCase)
                || action is null
                || !AllowedActions.Contains(action, StringComparer.OrdinalIgnoreCase))
            {
                context.Result = new RedirectToActionResult("ChangePassword", "Account", new { area = string.Empty, forced = true });
                return;
            }
        }

        await next();
    }
}
