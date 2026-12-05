using IMS.Core.Constants;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
using IMS.Service.Configuration;
using IMS.Service.Masters;
using IMS.Service.Purchase;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

/// <summary>
/// Purchase module. Purchase orders are implemented; goods receipts and supplier payments follow in
/// the next step (plan §8.4, D8).
/// </summary>
[Authorize]
public class PurchaseController : Controller
{
    private readonly IPurchaseOrderService _orderService;
    private readonly ISupplierService _supplierService;
    private readonly ISettingService _settingService;
    private readonly IWorkContext _workContext;

    public PurchaseController(
        IPurchaseOrderService orderService,
        ISupplierService supplierService,
        ISettingService settingService,
        IWorkContext workContext)
    {
        _orderService = orderService;
        _supplierService = supplierService;
        _settingService = settingService;
        _workContext = workContext;
    }

    // ---------------------------------------------------------------- purchase orders

    [HttpGet]
    [Route("Purchase/Orders")]
    [HasPermission(PermissionNames.PurchaseView)]
    public async Task<IActionResult> Orders()
    {
        SetHeader("Purchase Orders");

        var suppliers = await _supplierService.GetActiveAsync();

        return View(new PurchaseOrderListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search PO number, supplier or remarks...",
                ClearUrl = Url.Action(nameof(Orders)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        Enum.GetValues<PurchaseOrderStatus>()
                            .Select(s => new FilterOption(s.ToString(), s.DisplayName()))
                            .ToArray()),
                    new FilterSelect(
                        "ims-filter-supplier",
                        "Supplier",
                        "supplierId",
                        suppliers.Select(s => new FilterOption(s.Id.ToString(), s.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseView)]
    public async Task<IActionResult> OrderList()
    {
        var request = DataTableRequest.FromRequest(Request);

        var status = Request.Form["status"].ToString();

        var page = await _orderService.SearchAsync(new PurchaseOrderSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            SupplierId = ParseFormInt("supplierId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<PurchaseOrderListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Purchase/OrderCreate")]
    [HasPermission(PermissionNames.PurchaseCreate)]
    public async Task<IActionResult> OrderCreate()
    {
        SetHeader("New purchase order");

        return View("OrderForm", await BuildEditorAsync(new PurchaseOrderEditorViewModel()));
    }

    [HttpPost]
    [Route("Purchase/OrderCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseCreate)]
    public async Task<IActionResult> OrderCreate(PurchaseOrderEditorViewModel model)
    {
        SetHeader("New purchase order");

        if (!ModelState.IsValid)
        {
            return View("OrderForm", await BuildEditorAsync(model));
        }

        try
        {
            var result = await _orderService.CreateAsync(
                model.SupplierId,
                model.OrderDate,
                model.ExpectedDate,
                model.Remarks,
                ToLineInputs(model));

            TempData.ToastSuccess($"Purchase order {result.PoNo} was saved as a draft.");

            return RedirectToAction(nameof(OrderDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("OrderForm", await BuildEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Purchase/OrderEdit/{id:int}")]
    [HasPermission(PermissionNames.PurchaseCreate)]
    public async Task<IActionResult> OrderEdit(int id)
    {
        SetHeader("Edit purchase order");

        var details = await _orderService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        if (details.Status != PurchaseOrderStatus.Draft)
        {
            TempData.ToastError("Only a draft purchase order can be edited.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        var model = new PurchaseOrderEditorViewModel
        {
            Id = details.Id,
            SupplierId = details.SupplierId,
            OrderDate = details.OrderDate,
            ExpectedDate = details.ExpectedDate,
            Remarks = details.Remarks,
            Lines = details.Lines
                .Select(l => new PurchaseOrderLineEditViewModel
                {
                    ItemId = l.ItemId,
                    UomId = l.UomId,
                    Qty = l.Qty,
                    UnitPrice = l.UnitPrice,
                    TaxPercent = l.TaxPercent
                })
                .ToList()
        };

        return View("OrderForm", await BuildEditorAsync(model));
    }

    [HttpPost]
    [Route("Purchase/OrderEdit/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseCreate)]
    public async Task<IActionResult> OrderEdit(int id, PurchaseOrderEditorViewModel model)
    {
        SetHeader("Edit purchase order");

        model.Id = id;

        if (!ModelState.IsValid)
        {
            return View("OrderForm", await BuildEditorAsync(model));
        }

        try
        {
            var result = await _orderService.UpdateAsync(
                id,
                model.SupplierId,
                model.OrderDate,
                model.ExpectedDate,
                model.Remarks,
                ToLineInputs(model));

            TempData.ToastSuccess($"Purchase order {result.PoNo} was updated.");

            return RedirectToAction(nameof(OrderDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("OrderForm", await BuildEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Purchase/OrderDetails/{id:int}")]
    [HasPermission(PermissionNames.PurchaseView)]
    public async Task<IActionResult> OrderDetails(int id)
    {
        var details = await _orderService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Purchase order {details.PoNo}");

        return View(new PurchaseOrderDetailsViewModel { Details = details });
    }

    [HttpPost]
    [Route("Purchase/OrderApprove/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseApprove)]
    public async Task<IActionResult> OrderApprove(int id)
    {
        var userId = _workContext.UserId;

        if (userId is null)
        {
            return Forbid();
        }

        try
        {
            await _orderService.ApproveAsync(id, userId.Value);
            TempData.ToastSuccess("The purchase order was approved.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    [HttpPost]
    [Route("Purchase/OrderCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseCancel)]
    public async Task<IActionResult> OrderCancel(int id)
    {
        try
        {
            await _orderService.CancelAsync(id);
            TempData.ToastSuccess("The purchase order was cancelled.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    // ---------------------------------------------------------------- goods receipts and payments

    [HttpGet]
    [Route("Purchase/Receipts")]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public IActionResult Receipts() => Placeholder("Goods Receipts", PermissionNames.PurchaseReceive);

    [HttpGet]
    [Route("Purchase/Payments")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public IActionResult Payments() => Placeholder("Supplier Payments", PermissionNames.PaymentsManage);

    // ---------------------------------------------------------------- helpers

    private async Task<PurchaseOrderEditorViewModel> BuildEditorAsync(PurchaseOrderEditorViewModel model)
    {
        model.Suppliers = await _supplierService.GetActiveAsync();
        model.Items = await _orderService.GetItemOptionsAsync();

        if (model.DefaultTaxPercent == 0)
        {
            model.DefaultTaxPercent = await _settingService.GetDecimalAsync(
                SettingNames.PurchaseDefaultTaxPercent);
        }

        if (model.OrderDate == default)
        {
            model.OrderDate = DateTime.Today;
        }

        return model;
    }

    private static List<PurchaseOrderLineInput> ToLineInputs(PurchaseOrderEditorViewModel model) =>
        model.Lines
            .Where(line => line.ItemId > 0 && line.UomId > 0 && line.Qty > 0)
            .Select(line => new PurchaseOrderLineInput(
                line.ItemId,
                line.UomId,
                line.Qty,
                line.UnitPrice,
                line.TaxPercent))
            .ToList();

    private int? ParseFormInt(string key) =>
        int.TryParse(Request.Form[key], out var value) ? value : null;

    private IActionResult Placeholder(string title, string permission)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Purchase"), new(title) };
        return View("~/Views/Placeholder/ModulePage.cshtml", new PlaceholderViewModel(title, "Purchase", permission));
    }

    private void SetHeader(string title)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Purchase"), new(title) };
    }
}
