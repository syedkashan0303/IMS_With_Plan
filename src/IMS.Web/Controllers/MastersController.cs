using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

/// <summary>
/// Module skeleton. Each action is already guarded by its permission, the real screens
/// arrive in the next phase (see Claude_Plan.md, D3-D4).
/// </summary>
[Authorize]
public class MastersController : Controller
{
    [HttpGet]
    [Route("Masters/Items")]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Items() => Placeholder("Items", PermissionNames.MastersView);

    [HttpGet]
    [Route("Masters/Uoms")]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Uoms() => Placeholder("Units of Measure", PermissionNames.MastersView);

    [HttpGet]
    [Route("Masters/Categories")]
    [HasPermission(PermissionNames.MastersView)]
    public IActionResult Categories() => Placeholder("Item Categories", PermissionNames.MastersView);

    [HttpGet]
    [Route("Masters/Suppliers")]
    [HasPermission(PermissionNames.SuppliersManage)]
    public IActionResult Suppliers() => Placeholder("Suppliers", PermissionNames.SuppliersManage);

    [HttpGet]
    [Route("Masters/Customers")]
    [HasPermission(PermissionNames.CustomersManage)]
    public IActionResult Customers() => Placeholder("Customers", PermissionNames.CustomersManage);

    [HttpGet]
    [Route("Masters/Warehouses")]
    [HasPermission(PermissionNames.MastersManage)]
    public IActionResult Warehouses() => Placeholder("Warehouses", PermissionNames.MastersManage);

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Masters"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Masters", permission));
    }
}
