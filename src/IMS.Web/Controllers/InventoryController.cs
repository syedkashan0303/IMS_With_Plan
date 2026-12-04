using IMS.Core.Constants;
using IMS.Web.Authorization;
using IMS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class InventoryController : Controller
{
    [HttpGet]
    [Route("Inventory/StockOnHand")]
    [HasPermission(PermissionNames.InventoryView)]
    public IActionResult StockOnHand() => Placeholder("Stock on Hand", PermissionNames.InventoryView);

    [HttpGet]
    [Route("Inventory/Adjustments")]
    [HasPermission(PermissionNames.InventoryAdjust)]
    public IActionResult Adjustments() => Placeholder("Stock Adjustments", PermissionNames.InventoryAdjust);

    [HttpGet]
    [Route("Inventory/Transfers")]
    [HasPermission(PermissionNames.InventoryTransfer)]
    public IActionResult Transfers() => Placeholder("Stock Transfers", PermissionNames.InventoryTransfer);

    [HttpGet]
    [Route("Inventory/OpeningStock")]
    [HasPermission(PermissionNames.InventoryAdjust)]
    public IActionResult OpeningStock() => Placeholder("Opening Stock", PermissionNames.InventoryAdjust);

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Inventory"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Inventory", permission));
    }
}
