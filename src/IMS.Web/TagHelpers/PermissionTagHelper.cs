using IMS.Core.Interfaces;
using IMS.Service.Security;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace IMS.Web.TagHelpers;

/// <summary>
/// Removes the element when the signed-in user does not hold the given permission:
/// <c>&lt;button ims-permission="Users.Manage"&gt;</c>.
/// Server-side attributes remain the actual security boundary.
/// </summary>
[HtmlTargetElement("*", Attributes = "ims-permission")]
public sealed class PermissionTagHelper : TagHelper
{
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public PermissionTagHelper(IPermissionService permissionService, IWorkContext workContext)
    {
        _permissionService = permissionService;
        _workContext = workContext;
    }

    [HtmlAttributeName("ims-permission")]
    public string Permission { get; set; } = string.Empty;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        if (_workContext.UserId is { } userId
            && await _permissionService.AuthorizeAsync(userId, Permission))
        {
            return;
        }

        output.SuppressOutput();
    }
}
