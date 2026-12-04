using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class DashboardController : Controller
{
    [HttpGet]
    [HasPermission(PermissionNames.DashboardView)]
    public IActionResult Index()
    {
        ViewData["Title"] = "Dashboard";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home"), new("Dashboard") };
        return View();
    }
}
