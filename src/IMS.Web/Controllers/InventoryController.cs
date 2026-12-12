using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
using IMS.Service.Inventory;
using IMS.Service.Masters;
using IMS.Service.Security;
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
    private readonly IItemCategoryService _categoryService;
    private readonly IStockAdjustmentService _adjustmentService;
    private readonly IStockTransferService _transferService;
    private readonly IInventoryReportService _reportService;
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public InventoryController(
        IOpeningStockService openingStockService,
        IWarehouseService warehouseService,
        IItemCategoryService categoryService,
        IStockAdjustmentService adjustmentService,
        IStockTransferService transferService,
        IInventoryReportService reportService,
        IPermissionService permissionService,
        IWorkContext workContext)
    {
        _openingStockService = openingStockService;
        _warehouseService = warehouseService;
        _categoryService = categoryService;
        _adjustmentService = adjustmentService;
        _transferService = transferService;
        _reportService = reportService;
        _permissionService = permissionService;
        _workContext = workContext;
    }

    // ---------------------------------------------------------------- stock on hand

    [HttpGet]
    [Route("Inventory/StockOnHand")]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> StockOnHand()
    {
        SetHeader("Stock on Hand");

        var warehouses = await _warehouseService.GetAllAsync();
        var categories = await _categoryService.GetAllAsync();
        var showCost = await CanViewCostAsync();
        var canTransfer = await HasPermissionAsync(PermissionNames.InventoryTransfer);
        var summary = await _reportService.GetStockOnHandSummaryAsync(new StockOnHandQuery(), showCost);

        return View(new StockOnHandViewModel
        {
            ShowCost = showCost,
            CanTransfer = canTransfer,
            Summary = summary,
            Filter = new FilterBarModel
            {
                Placeholder = "Search item code or name...",
                ClearUrl = Url.Action(nameof(StockOnHand)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-category",
                        "Category",
                        "categoryId",
                        categories.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray()),
                    new FilterSelect(
                        "ims-filter-warehouse",
                        "Warehouse",
                        "warehouseId",
                        warehouses.Select(w => new FilterOption(w.Id.ToString(), w.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> StockOnHandList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var includeCost = await CanViewCostAsync();
        var query = new StockOnHandQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            CategoryId = ParseFormInt("categoryId"),
            WarehouseId = ParseFormInt("warehouseId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        };

        var page = await _reportService.GetStockOnHandAsync(query, includeCost);
        var summary = await _reportService.GetStockOnHandSummaryAsync(query, includeCost);

        return Json(new
        {
            draw = request.Draw,
            recordsTotal = page.TotalCount,
            recordsFiltered = page.TotalCount,
            data = page.ToList(),
            summary
        });
    }

    // ---------------------------------------------------------------- stock ledger

    [HttpGet]
    [Route("Inventory/StockLedger")]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> StockLedger(
        int? itemId,
        int? warehouseId,
        DateTime? from,
        DateTime? to,
        int page = 1)
    {
        SetHeader("Stock Ledger");

        var items = await _reportService.GetItemOptionsAsync();
        var warehouses = await _warehouseService.GetAllAsync();

        var selectedItem = itemId ?? items.FirstOrDefault()?.Id ?? 0;
        var selectedWarehouse = warehouseId ?? warehouses.FirstOrDefault()?.Id ?? 0;
        var fromDate = (from ?? DateTime.Today.AddMonths(-1)).Date;
        var toDate = (to ?? DateTime.Today).Date;
        var showCost = await CanViewCostAsync();

        var model = new StockLedgerViewModel
        {
            Items = items,
            Warehouses = warehouses,
            ItemId = selectedItem,
            WarehouseId = selectedWarehouse,
            From = fromDate,
            To = toDate,
            ShowCost = showCost
        };

        if (selectedItem <= 0 || selectedWarehouse <= 0)
        {
            return View(model);
        }

        try
        {
            var result = await _reportService.GetLedgerAsync(new StockLedgerQuery
            {
                ItemId = selectedItem,
                WarehouseId = selectedWarehouse,
                From = fromDate,
                To = toDate,
                PageIndex = page,
                PageSize = 50
            });

            return View(new StockLedgerViewModel
            {
                Items = items,
                Warehouses = warehouses,
                ItemId = selectedItem,
                WarehouseId = selectedWarehouse,
                From = fromDate,
                To = toDate,
                ShowCost = showCost,
                Page = result
            });
        }
        catch (BusinessException exception)
        {
            return View(new StockLedgerViewModel
            {
                Items = items,
                Warehouses = warehouses,
                ItemId = selectedItem,
                WarehouseId = selectedWarehouse,
                From = fromDate,
                To = toDate,
                ShowCost = showCost,
                Error = exception.Message
            });
        }
    }

    // ---------------------------------------------------------------- low stock

    [HttpGet]
    [Route("Inventory/LowStock")]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> LowStock()
    {
        SetHeader("Low Stock");

        var categories = await _categoryService.GetAllAsync();

        return View(new LowStockViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search item code or name...",
                ClearUrl = Url.Action(nameof(LowStock)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-category",
                        "Category",
                        "categoryId",
                        categories.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> LowStockList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _reportService.GetLowStockAsync(new LowStockQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            CategoryId = ParseFormInt("categoryId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<LowStockRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    // ---------------------------------------------------------------- adjustments

    [HttpGet]
    [Route("Inventory/Adjustments")]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> Adjustments()
    {
        SetHeader("Stock Adjustments");

        var warehouses = await _warehouseService.GetAllAsync();

        return View(new AdjustmentListViewModel
        {
            ShowCost = await CanViewCostAsync(),
            Filter = new FilterBarModel
            {
                Placeholder = "Search adjustment number or remarks...",
                ClearUrl = Url.Action(nameof(Adjustments)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-warehouse",
                        "Warehouse",
                        "warehouseId",
                        warehouses.Select(w => new FilterOption(w.Id.ToString(), w.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> AdjustmentList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var page = await _adjustmentService.SearchAsync(
            new AdjustmentSearchQuery
            {
                Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
                WarehouseId = ParseFormInt("warehouseId"),
                PageIndex = request.PageIndex,
                PageSize = request.PageSize,
                SortColumn = request.SortColumn,
                SortDirection = request.SortDirection
            },
            await CanViewCostAsync());

        return Json(DataTableResponse<AdjustmentHistoryRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Inventory/AdjustmentCreate")]
    [HasPermission(PermissionNames.InventoryAdjust)]
    public async Task<IActionResult> AdjustmentCreate(int? warehouseId)
    {
        SetHeader("Stock adjustment");

        return View(await BuildAdjustmentModelAsync(warehouseId, null));
    }

    /// <summary>
    /// Reloads the item sheet for a warehouse through an AJAX POST. Search/lookup data never travels
    /// over a GET request.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryAdjust)]
    public async Task<IActionResult> AdjustmentSheet(AdjustmentSheetRequest request)
    {
        var model = await BuildAdjustmentModelAsync(request.WarehouseId, null);

        return PartialView("_AdjustmentSheet", model);
    }

    [HttpPost]
    [Route("Inventory/AdjustmentCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryAdjust)]
    public async Task<IActionResult> AdjustmentCreate(AdjustmentViewModel model)
    {
        SetHeader("Stock adjustment");

        if (model.Reason is null)
        {
            ModelState.AddModelError(nameof(model.Reason), "Select a reason for the adjustment.");
        }

        var lines = model.Lines
            .Where(line => line.Qty is > 0)
            .Select(line => new AdjustmentLineInput(line.ItemId, line.Qty!.Value, line.UnitCost))
            .ToList();

        if (lines.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Enter a quantity for at least one item.");
        }

        if (!ModelState.IsValid || model.Reason is null)
        {
            return View(await BuildAdjustmentModelAsync(model.WarehouseId, model));
        }

        try
        {
            var result = await _adjustmentService.PostAsync(
                model.WarehouseId,
                model.Reason.Value,
                model.Remarks,
                lines,
                await CanApproveAdjustmentsAsync());

            TempData.ToastSuccess(
                $"Adjustment {result.AdjustmentNo} was posted with {result.LineCount} line(s).");

            return RedirectToAction(nameof(AdjustmentDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(await BuildAdjustmentModelAsync(model.WarehouseId, model));
        }
    }

    [HttpGet]
    [Route("Inventory/AdjustmentDetails/{id:int}")]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> AdjustmentDetails(int id)
    {
        var details = await _adjustmentService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Adjustment {details.AdjustmentNo}");

        return View(new AdjustmentDetailsViewModel
        {
            Details = details,
            ShowCost = await CanViewCostAsync()
        });
    }

    // ---------------------------------------------------------------- transfers

    [HttpGet]
    [Route("Inventory/Transfers")]
    [HasPermission(PermissionNames.InventoryView)]
    public IActionResult Transfers()
    {
        SetHeader("Stock Transfers");

        return View(new TransferListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search transfer number or remarks...",
                ClearUrl = Url.Action(nameof(Transfers)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        Enum.GetValues<StockDocumentStatus>()
                            .Select(s => new FilterOption(s.ToString(), s.DisplayName()))
                            .ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> TransferList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var status = Request.Form["status"].ToString();

        var page = await _transferService.SearchAsync(new TransferSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<TransferListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Inventory/TransferCreate")]
    [HasPermission(PermissionNames.InventoryTransfer)]
    public async Task<IActionResult> TransferCreate(int? itemId, int? fromWarehouseId, int? toWarehouseId)
    {
        SetHeader("Move stock");

        return View(await BuildTransferModelAsync(itemId, fromWarehouseId, toWarehouseId, null));
    }

    [HttpPost]
    [Route("Inventory/TransferCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryTransfer)]
    public async Task<IActionResult> TransferCreate(TransferCreateViewModel model)
    {
        SetHeader("Move stock");

        if (!ModelState.IsValid || model.QtyBase is null or <= 0)
        {
            return View(await BuildTransferModelAsync(
                model.ItemId,
                model.FromWarehouseId,
                model.ToWarehouseId,
                model));
        }

        try
        {
            var result = await _transferService.CreateAsync(
                model.FromWarehouseId,
                model.ToWarehouseId,
                model.Remarks,
                new[] { new TransferLineInput(model.ItemId, model.QtyBase.Value) });

            TempData.ToastSuccess($"Stock moved successfully ({result.TransferNo}).");

            return RedirectToAction(nameof(StockOnHand));
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(await BuildTransferModelAsync(
                model.ItemId,
                model.FromWarehouseId,
                model.ToWarehouseId,
                model));
        }
    }

    [HttpGet]
    [Route("Inventory/TransferDetails/{id:int}")]
    [HasPermission(PermissionNames.InventoryView)]
    public async Task<IActionResult> TransferDetails(int id)
    {
        var details = await _transferService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Transfer {details.TransferNo}");

        return View(new TransferDetailsViewModel
        {
            Details = details,
            ShowCost = await CanViewCostAsync()
        });
    }

    [HttpPost]
    [Route("Inventory/TransferPost/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.InventoryTransfer)]
    public async Task<IActionResult> TransferPost(int id)
    {
        try
        {
            var transferNo = await _transferService.PostAsync(id);
            TempData.ToastSuccess($"Transfer {transferNo} was posted. Stock moved at the source average cost.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(TransferDetails), new { id });
    }

    // ---------------------------------------------------------------- opening stock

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

    // ---------------------------------------------------------------- helpers

    private async Task<AdjustmentViewModel> BuildAdjustmentModelAsync(
        int? warehouseId,
        AdjustmentViewModel? posted)
    {
        var warehouses = await _warehouseService.GetAllAsync();
        var selected = warehouseId ?? warehouses.FirstOrDefault()?.Id ?? 0;

        var model = new AdjustmentViewModel
        {
            WarehouseId = selected,
            Date = DateTime.Today,
            Warehouses = warehouses,
            ShowCost = await CanViewCostAsync(),
            Reason = posted?.Reason,
            Remarks = posted?.Remarks
        };

        if (selected <= 0)
        {
            return model;
        }

        AdjustmentEntry? entry = null;

        try
        {
            entry = await _adjustmentService.GetEntryAsync(selected);
        }
        catch (BusinessException)
        {
            // The selected warehouse no longer exists; fall back to an empty sheet.
        }

        if (entry is null)
        {
            return model;
        }

        var entered = posted?.Lines
            .Where(line => line.Qty is > 0)
            .GroupBy(line => line.ItemId)
            .ToDictionary(group => group.Key, group => group.First());

        model.Lines = entry.Rows
            .Select(row =>
            {
                AdjustmentLineViewModel? typed = null;

                if (entered is not null && entered.TryGetValue(row.ItemId, out var found))
                {
                    typed = found;
                }

                return new AdjustmentLineViewModel
                {
                    ItemId = row.ItemId,
                    Code = row.Code,
                    Name = row.Name,
                    BaseUom = row.BaseUom,
                    SystemQty = row.SystemQty,
                    AvgCost = row.AvgCost,
                    Qty = typed?.Qty,
                    UnitCost = typed?.UnitCost ?? (model.ShowCost ? row.AvgCost : 0m)
                };
            })
            .ToList();

        return model;
    }

    private async Task<TransferCreateViewModel> BuildTransferModelAsync(
        int? itemId,
        int? fromWarehouseId,
        int? toWarehouseId,
        TransferCreateViewModel? posted)
    {
        var warehouses = await _warehouseService.GetAllAsync();

        var from = fromWarehouseId ?? posted?.FromWarehouseId ?? warehouses.FirstOrDefault()?.Id ?? 0;

        var model = new TransferCreateViewModel
        {
            FromWarehouseId = from,
            ToWarehouseId = toWarehouseId ?? posted?.ToWarehouseId
                ?? warehouses.FirstOrDefault(w => w.Id != from)?.Id
                ?? 0,
            ItemId = itemId ?? posted?.ItemId ?? 0,
            QtyBase = posted?.QtyBase,
            Remarks = posted?.Remarks,
            Warehouses = warehouses,
            ShowCost = await CanViewCostAsync()
        };

        if (from <= 0)
        {
            return model;
        }

        try
        {
            var rows = await _transferService.GetEntryAsync(from);
            model.AvailableItems = rows;

            if (model.ItemId > 0)
            {
                var row = rows.FirstOrDefault(r => r.ItemId == model.ItemId);

                if (row is not null)
                {
                    model.Code = row.Code;
                    model.Name = row.Name;
                    model.BaseUom = row.BaseUom;
                    model.QtyOnHand = row.QtyOnHand;
                    model.AvgCost = row.AvgCost;
                }
            }
        }
        catch (BusinessException)
        {
            // The warehouse disappeared between requests; the view shows the missing-data alert.
        }

        return model;
    }

    private int? ParseFormInt(string key) =>
        int.TryParse(Request.Form[key], out var value) ? value : null;

    private async Task<bool> CanViewCostAsync() =>
        await HasPermissionAsync(PermissionNames.ReportsViewCost);

    private async Task<bool> CanApproveAdjustmentsAsync() =>
        await HasPermissionAsync(PermissionNames.InventoryAdjustApprove);

    private async Task<bool> HasPermissionAsync(string permission)
    {
        var userId = _workContext.UserId;

        return userId.HasValue && await _permissionService.AuthorizeAsync(userId.Value, permission);
    }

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
}
