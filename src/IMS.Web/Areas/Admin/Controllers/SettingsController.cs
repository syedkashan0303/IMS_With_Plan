using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
[HasPermission(PermissionNames.SettingsManage)]
public class SettingsController : Controller
{
    [HttpGet]
    public IActionResult Index()
    {
        ViewData["Title"] = "Settings";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Administration"), new("Settings") };

        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel("Settings", "Administration", PermissionNames.SettingsManage));
    }
}
