using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class SalesController : Controller
{
    [HttpGet]
    [Route("Sales/Orders")]
    [HasPermission(PermissionNames.SalesView)]
    public IActionResult Orders() => Placeholder("Sales Orders", PermissionNames.SalesView);

    [HttpGet]
    [Route("Sales/Deliveries")]
    [HasPermission(PermissionNames.SalesDeliver)]
    public IActionResult Deliveries() => Placeholder("Deliveries", PermissionNames.SalesDeliver);

    [HttpGet]
    [Route("Sales/Invoices")]
    [HasPermission(PermissionNames.SalesInvoice)]
    public IActionResult Invoices() => Placeholder("Invoices", PermissionNames.SalesInvoice);

    [HttpGet]
    [Route("Sales/Payments")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public IActionResult Payments() => Placeholder("Customer Payments", PermissionNames.PaymentsManage);

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Sales"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Sales", permission));
    }
}
