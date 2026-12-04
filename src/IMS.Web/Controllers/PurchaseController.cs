using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class PurchaseController : Controller
{
    [HttpGet]
    [Route("Purchase/Orders")]
    [HasPermission(PermissionNames.PurchaseView)]
    public IActionResult Orders() => Placeholder("Purchase Orders", PermissionNames.PurchaseView);

    [HttpGet]
    [Route("Purchase/Receipts")]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public IActionResult Receipts() => Placeholder("Goods Receipts", PermissionNames.PurchaseReceive);

    [HttpGet]
    [Route("Purchase/Payments")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public IActionResult Payments() => Placeholder("Supplier Payments", PermissionNames.PaymentsManage);

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Purchase"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Purchase", permission));
    }
}
