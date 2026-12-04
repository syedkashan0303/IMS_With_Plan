using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class ReportsController : Controller
{
    [HttpGet]
    [Route("Reports")]
    [HasPermission(PermissionNames.ReportsView)]
    public IActionResult Index() => Placeholder("Reports", PermissionNames.ReportsView);

    [HttpGet]
    [Route("Reports/Profit")]
    [HasPermission(PermissionNames.ReportsViewCost)]
    public IActionResult Profit() => Placeholder("Cost & Profit", PermissionNames.ReportsViewCost);

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Reports"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Reports", permission));
    }
}
