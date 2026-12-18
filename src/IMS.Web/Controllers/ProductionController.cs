using IMS.Core.Constants;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
using IMS.Service.Masters;
using IMS.Service.Production;
using IMS.Service.Sales;
using IMS.Service.Security;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

/// <summary>
/// Production module (plan §8.6, D11–D12): Bill of Materials (versioning, multi-level explosion)
/// and Production Orders (Planned → Released → InProgress → Completed / Cancelled).
/// </summary>
[Authorize]
public class ProductionController : Controller
{
    private readonly IBomService _bomService;
    private readonly IProductionOrderService _orderService;
    private readonly IWarehouseService _warehouseService;
    private readonly ISalesOrderService _salesOrderService;
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public ProductionController(
        IBomService bomService,
        IProductionOrderService orderService,
        IWarehouseService warehouseService,
        ISalesOrderService salesOrderService,
        IPermissionService permissionService,
        IWorkContext workContext)
    {
        _bomService = bomService;
        _orderService = orderService;
        _warehouseService = warehouseService;
        _salesOrderService = salesOrderService;
        _permissionService = permissionService;
        _workContext = workContext;
    }

    // ---------------------------------------------------------------- bills of materials

    [HttpGet]
    [Route("Production/Bom")]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> Bom()
    {
        SetHeader("Bill of Materials");

        return View(new BomListViewModel
        {
            Summary = await _bomService.GetSummaryAsync(),
            Filter = new FilterBarModel
            {
                Placeholder = "Search BOM code or finished item...",
                ClearUrl = Url.Action(nameof(Bom)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-active",
                        "Status",
                        "isActive",
                        new[]
                        {
                            new FilterOption("true", "Active"),
                            new FilterOption("false", "Inactive")
                        })
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> BomList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var activeText = Request.Form["isActive"].ToString();
        bool? isActive = bool.TryParse(activeText, out var parsed) ? parsed : null;

        var page = await _bomService.SearchAsync(new BomSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            IsActive = isActive,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<BomListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Production/BomCreate")]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> BomCreate()
    {
        SetHeader("New bill of materials");
        return View("BomForm", await BuildBomEditorAsync(new BomEditorViewModel()));
    }

    [HttpPost]
    [Route("Production/BomCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> BomCreate(BomEditorViewModel model)
    {
        SetHeader("New bill of materials");

        if (!ModelState.IsValid)
        {
            return View("BomForm", await BuildBomEditorAsync(model));
        }

        if (await _bomService.HasAnyBomAsync(model.FinishedItemId))
        {
            ModelState.AddModelError(
                nameof(model.FinishedItemId),
                "A BOM already exists for this item. Open the existing BOM and use 'New version' instead.");
            return View("BomForm", await BuildBomEditorAsync(model));
        }

        try
        {
            var result = await _bomService.CreateAsync(
                model.FinishedItemId,
                model.OutputQtyBase,
                model.EffectiveFrom,
                model.IsActive,
                model.Notes,
                ToBomLineInputs(model));

            TempData.ToastSuccess($"BOM {result.BomCode} (v{result.Version}) was created.");
            return RedirectToAction(nameof(BomDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("BomForm", await BuildBomEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Production/BomEdit/{id:int}")]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> BomEdit(int id)
    {
        SetHeader("Edit bill of materials");

        var details = await _bomService.GetAsync(id);
        if (details is null)
        {
            return NotFound();
        }

        if (details.IsUsedInProduction)
        {
            TempData.ToastError("This BOM is already used in a production order. Create a new version instead.");
            return RedirectToAction(nameof(BomDetails), new { id });
        }

        var model = new BomEditorViewModel
        {
            Id = details.Id,
            Version = details.Version,
            BomCode = details.BomCode,
            FinishedItemId = details.FinishedItemId,
            OutputQtyBase = details.OutputQtyBase,
            EffectiveFrom = details.EffectiveFrom,
            IsActive = details.IsActive,
            Notes = details.Notes,
            Lines = details.Lines
                .Select(l => new BomLineEditViewModel
                {
                    ComponentItemId = l.ComponentItemId,
                    QtyBase = l.QtyBase,
                    ScrapPercent = l.ScrapPercent,
                    Remarks = l.Remarks
                })
                .ToList()
        };

        return View("BomForm", await BuildBomEditorAsync(model));
    }

    [HttpPost]
    [Route("Production/BomEdit/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> BomEdit(int id, BomEditorViewModel model)
    {
        SetHeader("Edit bill of materials");
        model.Id = id;

        if (!ModelState.IsValid)
        {
            return View("BomForm", await BuildBomEditorAsync(model));
        }

        if (await _bomService.HasAnyBomAsync(model.FinishedItemId))
        {
            ModelState.AddModelError(
                nameof(model.FinishedItemId),
                "A BOM already exists for this item. Open the existing BOM and use 'New version' instead.");
            return View("BomForm", await BuildBomEditorAsync(model));
        }

        try
        {
            var result = await _bomService.UpdateAsync(
                id,
                model.OutputQtyBase,
                model.EffectiveFrom,
                model.IsActive,
                model.Notes,
                ToBomLineInputs(model));

            TempData.ToastSuccess($"BOM {result.BomCode} (v{result.Version}) was updated.");
            return RedirectToAction(nameof(BomDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("BomForm", await BuildBomEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Production/BomDetails/{id:int}")]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> BomDetails(int id)
    {
        var details = await _bomService.GetAsync(id);
        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"BOM {details.BomCode} (v{details.Version})");
        return View(new BomDetailsViewModel { Details = details });
    }

    [HttpPost]
    [Route("Production/BomNewVersion/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> BomNewVersion(int id)
    {
        try
        {
            var result = await _bomService.CreateNewVersionAsync(id);
            TempData.ToastSuccess($"Created new active version {result.BomCode} (v{result.Version}).");
            return RedirectToAction(nameof(BomEdit), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
            return RedirectToAction(nameof(BomDetails), new { id });
        }
    }

    [HttpPost]
    [Route("Production/BomActivate/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> BomActivate(int id)
    {
        try
        {
            await _bomService.ActivateAsync(id);
            TempData.ToastSuccess("This BOM version is now active.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(BomDetails), new { id });
    }

    [HttpGet]
    [Route("Production/BomExplosion")]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> BomExplosion(int? finishedItemId, decimal? targetQtyBase)
    {
        SetHeader("BOM Explosion");

        var model = new BomExplosionViewModel
        {
            FinishedItemId = finishedItemId ?? 0,
            TargetQtyBase = targetQtyBase is > 0m ? targetQtyBase.Value : 1000m,
            FinishedItems = await _bomService.GetItemsWithActiveBomOptionsAsync()
        };

        if (model.FinishedItemId > 0)
        {
            try
            {
                model.Result = await _bomService.ExplodeAsync(model.FinishedItemId, model.TargetQtyBase);
            }
            catch (BusinessException exception)
            {
                ModelState.AddModelError(string.Empty, exception.Message);
            }
        }

        return View(model);
    }

    // ---------------------------------------------------------------- production orders

    [HttpGet]
    [Route("Production/Orders")]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> Orders()
    {
        SetHeader("Production Orders");

        var finishedItems = await _bomService.GetFinishedItemOptionsAsync();

        return View(new ProductionOrderListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search order number, item or BOM...",
                ClearUrl = Url.Action(nameof(Orders)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        Enum.GetValues<ProductionOrderStatus>()
                            .Select(s => new FilterOption(s.ToString(), s.DisplayName()))
                            .ToArray()),
                    new FilterSelect(
                        "ims-filter-item",
                        "Finished item",
                        "finishedItemId",
                        finishedItems.Select(i => new FilterOption(i.Id.ToString(), $"{i.Code} — {i.Name}")).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> OrderList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var status = Request.Form["status"].ToString();

        var page = await _orderService.SearchAsync(new ProductionOrderSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            FinishedItemId = ParseFormInt("finishedItemId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<ProductionOrderListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Production/OrderCreate")]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> OrderCreate(int? finishedItemId, decimal? plannedQtyBase, int? salesOrderId)
    {
        SetHeader("New production order");

        var model = new ProductionOrderCreateViewModel
        {
            FinishedItemId = finishedItemId ?? 0,
            PlannedQtyBase = plannedQtyBase is > 0m ? decimal.Round(plannedQtyBase.Value, 4) : 1000m,
            SalesOrderId = salesOrderId
        };

        return View(await BuildOrderCreateAsync(model));
    }

    [HttpPost]
    [Route("Production/OrderCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> OrderCreate(ProductionOrderCreateViewModel model)
    {
        SetHeader("New production order");

        if (!ModelState.IsValid)
        {
            return View(await BuildOrderCreateAsync(model));
        }

        try
        {
            var result = await _orderService.CreateAsync(
                model.FinishedItemId,
                model.PlannedQtyBase,
                model.OrderDate,
                model.SourceWarehouseId,
                model.OutputWarehouseId,
                model.PlannedStart,
                model.PlannedEnd,
                bomId: null,
                salesOrderId: model.SalesOrderId,
                remarks: model.Remarks);

            TempData.ToastSuccess($"Production order {result.ProdNo} was created.");
            return RedirectToAction(nameof(OrderDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(await BuildOrderCreateAsync(model));
        }
    }

    [HttpGet]
    [Route("Production/OrderDetails/{id:int}")]
    [HasPermission(PermissionNames.ProductionView)]
    public async Task<IActionResult> OrderDetails(int id)
    {
        var details = await _orderService.GetAsync(id);
        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Production order {details.ProdNo}");

        return View(new ProductionOrderDetailsViewModel
        {
            Details = details,
            ShowCost = await CanViewCostAsync()
        });
    }

    [HttpPost]
    [Route("Production/OrderRelease/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> OrderRelease(int id)
    {
        try
        {
            await _orderService.ReleaseAsync(id);
            TempData.ToastSuccess("Production order was released to the shop floor.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    [HttpPost]
    [Route("Production/OrderCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionManage)]
    public async Task<IActionResult> OrderCancel(int id)
    {
        try
        {
            await _orderService.CancelAsync(id);
            TempData.ToastSuccess("Production order was cancelled.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    [HttpGet]
    [Route("Production/OrderIssue/{id:int}")]
    [HasPermission(PermissionNames.ProductionIssue)]
    public async Task<IActionResult> OrderIssue(int id)
    {
        var order = await _orderService.GetAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        if (order.Status is not (ProductionOrderStatus.Released or ProductionOrderStatus.InProgress))
        {
            TempData.ToastError("Materials can only be issued to a released or in-progress order.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        SetHeader($"Issue materials — {order.ProdNo}");

        return View(new ProductionMaterialMovementViewModel
        {
            ProdOrderId = id,
            MovementDate = DateTime.Today,
            Order = order,
            Lines = order.Materials
                .Select(m => new ProductionMaterialMovementLineViewModel
                {
                    ItemId = m.ItemId,
                    QtyBase = Math.Max(0m, m.RequiredQtyBase - m.NetIssuedQtyBase)
                })
                .ToList()
        });
    }

    [HttpPost]
    [Route("Production/OrderIssue/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionIssue)]
    public async Task<IActionResult> OrderIssue(int id, ProductionMaterialMovementViewModel model)
    {
        var order = await _orderService.GetAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        SetHeader($"Issue materials — {order.ProdNo}");
        model.ProdOrderId = id;
        model.Order = order;

        try
        {
            var inputs = model.Lines
                .Where(l => l.ItemId > 0 && l.QtyBase > 0m)
                .Select(l => new ProductionMaterialIssueInput(l.ItemId, l.QtyBase))
                .ToList();

            await _orderService.IssueMaterialAsync(id, model.MovementDate, inputs, model.Remarks);
            TempData.ToastSuccess("Materials were issued to production.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
    }

    [HttpGet]
    [Route("Production/OrderReturn/{id:int}")]
    [HasPermission(PermissionNames.ProductionIssue)]
    public async Task<IActionResult> OrderReturn(int id)
    {
        var order = await _orderService.GetAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        if (order.Status != ProductionOrderStatus.InProgress)
        {
            TempData.ToastError("Materials can only be returned from an in-progress production order.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        SetHeader($"Return materials — {order.ProdNo}");

        return View(new ProductionMaterialMovementViewModel
        {
            ProdOrderId = id,
            MovementDate = DateTime.Today,
            Order = order,
            Lines = order.Materials
                .Select(m => new ProductionMaterialMovementLineViewModel
                {
                    ItemId = m.ItemId,
                    QtyBase = 0m
                })
                .ToList()
        });
    }

    [HttpPost]
    [Route("Production/OrderReturn/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionIssue)]
    public async Task<IActionResult> OrderReturn(int id, ProductionMaterialMovementViewModel model)
    {
        var order = await _orderService.GetAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        SetHeader($"Return materials — {order.ProdNo}");
        model.ProdOrderId = id;
        model.Order = order;

        try
        {
            var inputs = model.Lines
                .Where(l => l.ItemId > 0 && l.QtyBase > 0m)
                .Select(l => new ProductionMaterialReturnInput(l.ItemId, l.QtyBase))
                .ToList();

            await _orderService.ReturnMaterialAsync(id, model.MovementDate, inputs, model.Remarks);
            TempData.ToastSuccess("Unused materials were returned to the store.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
    }

    [HttpGet]
    [Route("Production/OrderComplete/{id:int}")]
    [HasPermission(PermissionNames.ProductionComplete)]
    public async Task<IActionResult> OrderComplete(int id)
    {
        var order = await _orderService.GetAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        if (order.Status != ProductionOrderStatus.InProgress)
        {
            TempData.ToastError("Only an in-progress production order can be completed.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        SetHeader($"Complete production — {order.ProdNo}");

        return View(new ProductionOrderCompleteViewModel
        {
            ProdOrderId = id,
            CompletionDate = DateTime.Today,
            GoodQtyBase = order.PlannedQtyBase,
            ScrapQtyBase = 0m,
            Order = order
        });
    }

    [HttpPost]
    [Route("Production/OrderComplete/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.ProductionComplete)]
    public async Task<IActionResult> OrderComplete(int id, ProductionOrderCompleteViewModel model)
    {
        var order = await _orderService.GetAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        SetHeader($"Complete production — {order.ProdNo}");
        model.ProdOrderId = id;
        model.Order = order;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            await _orderService.CompleteAsync(
                id,
                model.CompletionDate,
                model.GoodQtyBase,
                model.ScrapQtyBase,
                model.LaborCost,
                model.OverheadCost,
                model.Remarks);

            TempData.ToastSuccess("Production order completed and finished goods posted to stock.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
    }

    // ---------------------------------------------------------------- helpers

    private async Task<BomEditorViewModel> BuildBomEditorAsync(BomEditorViewModel model)
    {
        // On create, only show finished/semi-finished items that do not already have a BOM.
        model.FinishedItems = model.Id > 0
            ? await _bomService.GetFinishedItemOptionsAsync()
            : await _bomService.GetAvailableFinishedItemOptionsAsync();
        model.ComponentItems = await _bomService.GetComponentItemOptionsAsync();

        if (model.EffectiveFrom == default)
        {
            model.EffectiveFrom = DateTime.Today;
        }

        if (model.OutputQtyBase <= 0m)
        {
            model.OutputQtyBase = 1000m;
        }

        return model;
    }

    private async Task<ProductionOrderCreateViewModel> BuildOrderCreateAsync(ProductionOrderCreateViewModel model)
    {
        var warehouses = await _warehouseService.GetAllAsync();

        model.FinishedItems = await _bomService.GetFinishedItemOptionsAsync();
        model.Warehouses = warehouses;

        if (model.SourceWarehouseId <= 0 && warehouses.Count > 0)
        {
            var raw = warehouses.FirstOrDefault(w => w.Type == WarehouseType.RawMaterialStore) ?? warehouses[0];
            model.SourceWarehouseId = raw.Id;
        }

        if (model.OutputWarehouseId <= 0 && warehouses.Count > 0)
        {
            var fg = warehouses.FirstOrDefault(w => w.Type == WarehouseType.FinishedGoods) ?? warehouses[0];
            model.OutputWarehouseId = fg.Id;
        }

        if (model.OrderDate == default)
        {
            model.OrderDate = DateTime.Today;
        }

        if (model.SalesOrderId.HasValue && string.IsNullOrWhiteSpace(model.SalesOrderNo))
        {
            var so = await _salesOrderService.GetAsync(model.SalesOrderId.Value);
            model.SalesOrderNo = so?.SoNo;
        }

        return model;
    }

    private static List<BomLineInput> ToBomLineInputs(BomEditorViewModel model) =>
        model.Lines
            .Where(l => l.ComponentItemId > 0 && l.QtyBase > 0m)
            .Select(l => new BomLineInput(l.ComponentItemId, l.QtyBase, l.ScrapPercent, l.Remarks))
            .ToList();

    private async Task<bool> CanViewCostAsync() =>
        _workContext.UserId is { } userId
        && await _permissionService.AuthorizeAsync(userId, PermissionNames.ReportsViewCost);

    private int? ParseFormInt(string key) =>
        int.TryParse(Request.Form[key], out var value) ? value : null;

    private void SetHeader(string title)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Production"), new(title) };
    }
}
