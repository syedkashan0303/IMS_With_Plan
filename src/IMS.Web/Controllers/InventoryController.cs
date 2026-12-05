using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Exceptions;
using IMS.Service.Inventory;
using IMS.Service.Masters;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
public class InventoryController : Controller
{
    private readonly IOpeningStockService _openingStockService;
    private readonly IWarehouseService _warehouseService;

    public InventoryController(
        IOpeningStockService openingStockService,
        IWarehouseService warehouseService)
    {
        _openingStockService = openingStockService;
        _warehouseService = warehouseService;
    }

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
    public async Task<IActionResult> OpeningStock(int? warehouseId)
    {
        SetHeader("Opening Stock");

        var warehouses = await _warehouseService.GetAllAsync();
        var selected = warehouseId ?? warehouses.FirstOrDefault()?.Id;

        if (selected is null)
        {
            return View(new OpeningStockViewModel { Date = DateTime.Today });
        }

        var entry = await TryGetEntryAsync(selected.Value);

        if (entry is null && warehouses.Count > 0)
        {
            entry = await TryGetEntryAsync(warehouses[0].Id);
        }

        if (entry is null)
        {
            return View(new OpeningStockViewModel { Date = DateTime.Today, Warehouses = warehouses });
        }

        return View(BuildModel(entry, warehouses));
    }

    [HttpPost]
    [Route("Inventory/OpeningStock")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryAdjust)]
    public async Task<IActionResult> OpeningStock(OpeningStockViewModel model)
    {
        SetHeader("Opening Stock");

        var warehouses = await _warehouseService.GetAllAsync();

        if (!ModelState.IsValid)
        {
            return View(await BuildModelForRetryAsync(model, warehouses));
        }

        try
        {
            var lines = model.Lines
                .Where(line => line.QtyBase > 0)
                .Select(line => new OpeningStockLineInput(line.ItemId, line.QtyBase, line.UnitCost))
                .ToList();

            var count = await _openingStockService.PostAsync(model.WarehouseId, lines);

            TempData.ToastSuccess($"{count} opening stock line(s) were posted.");
            return RedirectToAction(nameof(OpeningStock), new { warehouseId = model.WarehouseId });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(await BuildModelForRetryAsync(model, warehouses));
        }
    }

    private async Task<OpeningStockViewModel> BuildModelForRetryAsync(
        OpeningStockViewModel posted,
        IReadOnlyList<Warehouse> warehouses)
    {
        var entry = await TryGetEntryAsync(posted.WarehouseId);

        if (entry is null && warehouses.Count > 0)
        {
            entry = await TryGetEntryAsync(warehouses[0].Id);
        }

        if (entry is null)
        {
            return new OpeningStockViewModel { Date = DateTime.Today, Warehouses = warehouses };
        }

        var model = BuildModel(entry, warehouses);

        // Keep what the user typed for the rows that can still be posted.
        var entered = posted.Lines
            .Where(line => line.QtyBase > 0)
            .GroupBy(line => line.ItemId)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var line in model.Lines)
        {
            if (line.IsPosted || !entered.TryGetValue(line.ItemId, out var input))
            {
                continue;
            }

            line.QtyBase = input.QtyBase;
            line.UnitCost = input.UnitCost;
        }

        return model;
    }

    private async Task<OpeningStockEntry?> TryGetEntryAsync(int warehouseId)
    {
        if (warehouseId <= 0)
        {
            return null;
        }

        try
        {
            return await _openingStockService.GetEntryAsync(warehouseId);
        }
        catch (BusinessException)
        {
            return null;
        }
    }

    private static OpeningStockViewModel BuildModel(
        OpeningStockEntry entry,
        IReadOnlyList<Warehouse> warehouses) => new()
    {
        WarehouseId = entry.WarehouseId,
        Date = DateTime.Today,
        Warehouses = warehouses,
        Lines = entry.Rows
            .Select(row => new OpeningStockLineViewModel
            {
                ItemId = row.ItemId,
                Code = row.Code,
                Name = row.Name,
                BaseUom = row.BaseUom,
                QtyOnHand = row.QtyOnHand,
                AvgCost = row.AvgCost,
                IsPosted = row.IsPosted,
                QtyBase = 0m,
                UnitCost = row.IsPosted ? 0m : row.AvgCost
            })
            .ToList()
    };

    private void SetHeader(string title)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem>
        {
            new("Home", "/"),
            new("Inventory"),
            new(title)
        };
    }

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Inventory"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Inventory", permission));
    }
}
