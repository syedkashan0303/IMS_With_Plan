using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class ProductionController : Controller
{
    [HttpGet]
    [Route("Production/Bom")]
    [HasPermission(PermissionNames.ProductionView)]
    public IActionResult Bom() => Placeholder("Bill of Materials", PermissionNames.ProductionView);

    [HttpGet]
    [Route("Production/Orders")]
    [HasPermission(PermissionNames.ProductionView)]
    public IActionResult Orders() => Placeholder("Production Orders", PermissionNames.ProductionView);

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Production"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Production", permission));
    }
}
