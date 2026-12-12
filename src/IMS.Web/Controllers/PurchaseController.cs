using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
using IMS.Service.Configuration;
using IMS.Service.Masters;
using IMS.Service.Purchase;
using IMS.Service.Security;
using IMS.Web.Authorization;
using IMS.Web.Infrastructure;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

/// <summary>
/// Purchase module: purchase orders (create, edit, approve, close, cancel, print) and goods receipts
/// against purchase orders (full or partial multi-line receiving, stock IN, reversal).
/// </summary>
[Authorize]
public class PurchaseController : Controller
{
    private readonly IPurchaseOrderService _orderService;
    private readonly IGoodsReceiptService _receiptService;
    private readonly IExpenseTypeService _expenseTypeService;
    private readonly ISupplierPaymentService _paymentService;
    private readonly ISupplierService _supplierService;
    private readonly IWarehouseService _warehouseService;
    private readonly ISettingService _settingService;
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public PurchaseController(
        IPurchaseOrderService orderService,
        IGoodsReceiptService receiptService,
        IExpenseTypeService expenseTypeService,
        ISupplierPaymentService paymentService,
        ISupplierService supplierService,
        IWarehouseService warehouseService,
        ISettingService settingService,
        IPermissionService permissionService,
        IWorkContext workContext)
    {
        _orderService = orderService;
        _receiptService = receiptService;
        _expenseTypeService = expenseTypeService;
        _paymentService = paymentService;
        _supplierService = supplierService;
        _warehouseService = warehouseService;
        _settingService = settingService;
        _permissionService = permissionService;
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

    [HttpPost]
    [Route("Purchase/SupplierLastPrices")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseCreate)]
    public async Task<IActionResult> SupplierLastPrices([FromForm] int supplierId)
    {
        if (supplierId <= 0)
        {
            return Json(new Dictionary<int, decimal>());
        }

        var prices = await _orderService.GetLastPurchasePricesAsync(supplierId);
        return Json(prices);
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
                ToLineInputs(model),
                HttpContext.RequestAborted,
                model.OrderScope,
                model.Country,
                model.CurrencyCode,
                totalPkr: null);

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
            TempData.ToastError("Once created, a purchase order cannot be edited.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        var model = new PurchaseOrderEditorViewModel
        {
            Id = details.Id,
            SupplierId = details.SupplierId,
            OrderScope = details.OrderScope,
            Country = details.Country,
            CurrencyCode = details.CurrencyCode,
            OrderDate = details.OrderDate,
            ExpectedDate = details.ExpectedDate,
            Remarks = details.Remarks,
            Lines = details.Lines
                .Select(l => new PurchaseOrderLineEditViewModel
                {
                    ItemId = l.ItemId,
                    UomId = l.UomId,
                    Qty = l.Qty,
                    UnitPrice = string.Equals(details.CurrencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase)
                        ? l.UnitPrice
                        : l.UnitPriceFc,
                    UnitPricePkr = string.Equals(details.CurrencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase)
                        ? null
                        : l.UnitPrice,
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
                ToLineInputs(model),
                HttpContext.RequestAborted,
                model.OrderScope,
                model.Country,
                model.CurrencyCode,
                totalPkr: null);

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

        var canReceive = details.Status is PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived;

        var canReceiveLines = canReceive
                              && _workContext.UserId is { } userId
                              && await _permissionService.AuthorizeAsync(
                                  userId, PermissionNames.PurchaseReceive);

        var poPayment = await _paymentService.GetOrderPaymentByPoIdAsync(id);

        return View(new PurchaseOrderDetailsViewModel
        {
            Details = details,
            CanReceiveLines = canReceiveLines,
            Warehouses = canReceiveLines
                ? await _warehouseService.GetAllAsync()
                : Array.Empty<Warehouse>(),
            PoPaymentId = poPayment?.Id,
            PaymentStatus = poPayment?.Status
        });
    }

    [HttpGet]
    [Route("Purchase/OrderPrint/{id:int}")]
    [HasPermission(PermissionNames.PurchaseView)]
    public async Task<IActionResult> OrderPrint(int id)
    {
        var details = await _orderService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        var companyName = await _settingService.GetValueAsync(SettingNames.CompanyName);
        var companyAddress = await _settingService.GetValueAsync(SettingNames.CompanyAddress);
        var companyPhone = await _settingService.GetValueAsync(SettingNames.CompanyPhone);

        return View(new PurchaseOrderPrintViewModel
        {
            Details = details,
            CompanyName = string.IsNullOrWhiteSpace(companyName) ? "Button Company" : companyName,
            CompanyAddress = companyAddress,
            CompanyPhone = companyPhone
        });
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
    [Route("Purchase/OrderClose/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseApprove)]
    public async Task<IActionResult> OrderClose(int id)
    {
        try
        {
            await _orderService.CloseAsync(id);
            TempData.ToastSuccess("The purchase order was closed.");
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

    // ---------------------------------------------------------------- receiving & goods receipts

    [HttpGet]
    [Route("Purchase/OrderReceive/{id:int}")]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public async Task<IActionResult> OrderReceive(int id)
    {
        var prep = await _receiptService.GetPoReceivePreparationAsync(id);

        if (prep is null)
        {
            return NotFound();
        }

        if (prep.Status is not (PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived))
        {
            TempData.ToastError("Goods can only be received against an approved or partially received purchase order.");
            return await CanViewOrdersAsync()
                ? RedirectToAction(nameof(OrderDetails), new { id })
                : RedirectToAction(nameof(Receipts));
        }

        SetHeader($"Receive purchase order {prep.PoNo}");

        var model = new PurchaseOrderReceiveViewModel
        {
            PoId = id,
            ReceiptDate = DateTime.Today < prep.OrderDate.Date ? prep.OrderDate.Date : DateTime.Today,
            GoodsTotalPkr = string.Equals(prep.CurrencyCode, CurrencyCatalog.BaseCurrency, StringComparison.OrdinalIgnoreCase)
                ? null
                : prep.PoTotal,
            Lines = prep.Lines
                .Select(l => new PurchaseOrderReceiveLineViewModel
                {
                    PoLineId = l.PoLineId,
                    Qty = l.PendingQty,
                    UnitPrice = l.UnitPrice
                })
                .ToList()
        };

        return View("OrderReceive", await BuildReceiveModelAsync(model, prep));
    }

    [HttpGet]
    [Route("Purchase/ReceiptCreate")]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public async Task<IActionResult> ReceiptCreate(int? poId)
    {
        if (poId.HasValue && poId.Value > 0)
        {
            return RedirectToAction(nameof(OrderReceive), new { id = poId.Value });
        }

        SetHeader("Receive purchase order");

        var model = new PurchaseOrderReceiveViewModel
        {
            ReceivableOrders = await _receiptService.GetReceivableOrdersAsync()
        };

        return View("OrderReceive", model);
    }

    [HttpPost]
    [Route("Purchase/OrderReceive/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public async Task<IActionResult> OrderReceive(int id, PurchaseOrderReceiveViewModel model)
    {
        model.PoId = id;
        var prep = await _receiptService.GetPoReceivePreparationAsync(id);

        if (prep is null)
        {
            return NotFound();
        }

        SetHeader($"Receive purchase order {prep.PoNo}");

        if (!ModelState.IsValid)
        {
            return View("OrderReceive", await BuildReceiveModelAsync(model, prep));
        }

        try
        {
            var inputs = model.Lines
                .Select(l => new PoReceiptLineInput(l.PoLineId, l.Qty, l.UnitPrice))
                .ToList();

            var expenses = model.Expenses
                .Where(e => e.ExpenseTypeId > 0 && e.Amount > 0m)
                .Select(e => new GrnExpenseInput(
                    e.ExpenseTypeId,
                    e.Amount,
                    e.PartyName,
                    e.BillNo,
                    e.Remarks,
                    e.AddToSupplierPayment))
                .ToList();

            var result = await _receiptService.PostFromPoAsync(
                id,
                model.WarehouseId,
                model.ReceiptDate,
                model.SupplierInvoiceNo,
                model.OtherCharges,
                model.Remarks,
                inputs,
                HttpContext.RequestAborted,
                model.GoodsTotalPkr,
                expenses.Count > 0 ? expenses : null);

            var statusText = result.PoStatus?.DisplayName() ?? "Updated";
            TempData.ToastSuccess(
                $"Goods receipt {result.GrnNo} was posted. Purchase order status: {statusText}.");

            return await CanViewOrdersAsync()
                ? RedirectToAction(nameof(OrderDetails), new { id })
                : RedirectToAction(nameof(ReceiptDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("OrderReceive", await BuildReceiveModelAsync(model, prep));
        }
    }

    [HttpPost]
    [Route("Purchase/OrderReceiveLine/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public async Task<IActionResult> OrderReceiveLine(int id, int poLineId, int warehouseId)
    {
        try
        {
            var result = await _receiptService.ReceivePendingLineAsync(id, poLineId, warehouseId);

            var statusText = result.PoStatus?.DisplayName() ?? "Updated";
            TempData.ToastSuccess(
                $"Item received on goods receipt {result.GrnNo}. Purchase order status: {statusText}.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    [HttpGet]
    [Route("Purchase/Receipts")]
    public async Task<IActionResult> Receipts()
    {
        if (!await CanViewReceiptsAsync())
        {
            return Forbid();
        }

        SetHeader("Goods Receipts");

        var suppliers = await _supplierService.GetActiveAsync();
        var warehouses = await _warehouseService.GetAllAsync();

        return View(new GoodsReceiptListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search GRN number, PO number, supplier or invoice...",
                ClearUrl = Url.Action(nameof(Receipts)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        new[]
                        {
                            new FilterOption(GoodsReceiptStatus.Posted.ToString(), GoodsReceiptStatus.Posted.DisplayName()),
                            new FilterOption(GoodsReceiptStatus.Cancelled.ToString(), GoodsReceiptStatus.Cancelled.DisplayName())
                        }),
                    new FilterSelect(
                        "ims-filter-supplier",
                        "Supplier",
                        "supplierId",
                        suppliers.Select(s => new FilterOption(s.Id.ToString(), s.Name)).ToArray()),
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
    public async Task<IActionResult> ReceiptList()
    {
        if (!await CanViewReceiptsAsync())
        {
            return Forbid();
        }

        var request = DataTableRequest.FromRequest(Request);
        var status = Request.Form["status"].ToString();

        var page = await _receiptService.SearchAsync(new GoodsReceiptSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            SupplierId = ParseFormInt("supplierId"),
            WarehouseId = ParseFormInt("warehouseId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<GoodsReceiptListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Purchase/ReceiptDetails/{id:int}")]
    public async Task<IActionResult> ReceiptDetails(int id)
    {
        if (!await CanViewReceiptsAsync())
        {
            return Forbid();
        }

        var details = await _receiptService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Goods receipt {details.GrnNo}");

        return View(new GoodsReceiptDetailsViewModel
        {
            Details = details,
            ShowCost = await CanViewCostAsync()
        });
    }

    [HttpPost]
    [Route("Purchase/ReceiptCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseCancel)]
    public async Task<IActionResult> ReceiptCancel(int id)
    {
        try
        {
            await _receiptService.CancelAsync(id);
            TempData.ToastSuccess("The goods receipt was cancelled and stock was reversed.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(ReceiptDetails), new { id });
    }

    // ---------------------------------------------------------------- supplier payments

    [HttpGet]
    [Route("Purchase/Payments")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> Payments()
    {
        SetHeader("Supplier Payments");

        var suppliers = await _supplierService.GetActiveAsync();

        return View(new SupplierPaymentListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search PO number or supplier...",
                ClearUrl = Url.Action(nameof(Payments)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-supplier",
                        "Supplier",
                        "supplierId",
                        suppliers.Select(s => new FilterOption(s.Id.ToString(), s.Name)).ToArray()),
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        Enum.GetValues<SupplierPaymentStatus>()
                            .Select(s => new FilterOption(s.ToString(), s.DisplayName()))
                            .ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var status = Request.Form["status"].ToString();

        var page = await _paymentService.SearchOrderPaymentsAsync(new PurchaseOrderPaymentSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            SupplierId = ParseFormInt("supplierId"),
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<PurchaseOrderPaymentListRow>.Create(
            request.Draw,
            page.TotalCount,
            page.ToList()));
    }

    [HttpGet]
    [Route("Purchase/PaymentCreate")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCreate(int? supplierId)
    {
        SetHeader("New supplier payment");

        var model = new SupplierPaymentEditorViewModel
        {
            SupplierId = supplierId ?? 0
        };

        return View(await BuildPaymentEditorAsync(model));
    }

    [HttpPost]
    [Route("Purchase/PaymentCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCreate(SupplierPaymentEditorViewModel model)
    {
        SetHeader("New supplier payment");

        if (!ModelState.IsValid)
        {
            return View(await BuildPaymentEditorAsync(model));
        }

        try
        {
            var result = await _paymentService.CreateAsync(
                model.SupplierId,
                model.Date,
                model.Amount,
                model.Method,
                model.RefNo,
                model.Remarks,
                model.Allocations
                    .Where(a => a.GrnId > 0 && a.Amount > 0m)
                    .Select(a => new SupplierPaymentAllocationInput(a.GrnId, a.Amount))
                    .ToList());

            TempData.ToastSuccess($"Supplier payment {result.PayNo} was saved.");
            return RedirectToAction(nameof(PaymentDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(await BuildPaymentEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Purchase/PaymentDetails/{id:int}")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentDetails(int id)
    {
        var details = await _paymentService.GetOrderPaymentAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"PO Payment — {details.PoNo}");

        return View(new PurchaseOrderPaymentDetailsViewModel
        {
            Details = details,
            NewPayment = new AddPoPaymentInstallmentInput
            {
                Date = DateTime.Today,
                Amount = details.RemainingAmount
            }
        });
    }

    [HttpPost]
    [Route("Purchase/PaymentAddInstallment/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentAddInstallment(int id, [Bind(Prefix = "NewPayment")] AddPoPaymentInstallmentInput newPayment)
    {
        var details = await _paymentService.GetOrderPaymentAsync(id);
        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"PO Payment — {details.PoNo}");

        if (!ModelState.IsValid)
        {
            return View(nameof(PaymentDetails), new PurchaseOrderPaymentDetailsViewModel
            {
                Details = details,
                NewPayment = newPayment
            });
        }

        try
        {
            var result = await _paymentService.AddInstallmentAsync(
                id,
                newPayment.Date,
                newPayment.Amount,
                newPayment.Method,
                newPayment.RefNo,
                newPayment.Remarks);

            TempData.ToastSuccess($"Payment {result.PayNo} ({result.Amount:#,##0.00}) was recorded.");
            return RedirectToAction(nameof(PaymentDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(PaymentDetails), new PurchaseOrderPaymentDetailsViewModel
            {
                Details = details,
                NewPayment = newPayment
            });
        }
    }

    [HttpPost]
    [Route("Purchase/PaymentCancelInstallment/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCancelInstallment(int id, int poPaymentId)
    {
        try
        {
            await _paymentService.CancelAsync(id);
            TempData.ToastSuccess("The payment installment was cancelled and reversed.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(PaymentDetails), new { id = poPaymentId });
    }

    [HttpPost]
    [Route("Purchase/PaymentCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCancel(int id)
    {
        try
        {
            await _paymentService.CancelAsync(id);
            TempData.ToastSuccess("The supplier payment was cancelled and its allocations were reversed.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(Payments));
    }

    [HttpGet]
    [Route("Purchase/SupplierLedger")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> SupplierLedger(int? supplierId, DateTime? from, DateTime? to)
    {
        SetHeader("Supplier Ledger");

        var suppliers = await _supplierService.GetActiveAsync();
        SupplierLedgerPage? page = null;

        if (supplierId is > 0)
        {
            try
            {
                page = await _paymentService.GetLedgerAsync(new SupplierLedgerQuery
                {
                    SupplierId = supplierId.Value,
                    From = from,
                    To = to
                });
            }
            catch (BusinessException exception)
            {
                ViewData["LedgerError"] = exception.Message;
            }
        }

        return View(new SupplierLedgerViewModel
        {
            SupplierId = supplierId ?? 0,
            From = from,
            To = to,
            Suppliers = suppliers,
            Page = page
        });
    }

    // ---------------------------------------------------------------- helpers

    private async Task<SupplierPaymentEditorViewModel> BuildPaymentEditorAsync(
        SupplierPaymentEditorViewModel model)
    {
        model.Suppliers = await _supplierService.GetActiveAsync();

        if (model.Date == default)
        {
            model.Date = DateTime.Today;
        }

        if (model.SupplierId > 0)
        {
            model.OutstandingReceipts = await _paymentService.GetOutstandingGrnsAsync(model.SupplierId);
        }

        return model;
    }

    private async Task<PurchaseOrderEditorViewModel> BuildEditorAsync(PurchaseOrderEditorViewModel model)
    {
        model.Suppliers = await _supplierService.GetActiveAsync();
        model.Items = await _orderService.GetItemOptionsAsync();

        if (model.SupplierId > 0)
        {
            model.LastPricesByItem = await _orderService.GetLastPurchasePricesAsync(model.SupplierId);
        }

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

    [HttpPost]
    [Route("Purchase/CreateExpenseType")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PurchaseReceive)]
    public async Task<IActionResult> CreateExpenseType([FromForm] string name, [FromForm] string? description)
    {
        try
        {
            var created = await _expenseTypeService.CreateAsync(name, description);
            return Json(new { ok = true, id = created.Id, name = created.Name });
        }
        catch (BusinessException exception)
        {
            return BadRequest(new { ok = false, message = exception.Message });
        }
    }

    private async Task<PurchaseOrderReceiveViewModel> BuildReceiveModelAsync(
        PurchaseOrderReceiveViewModel model,
        PoReceivePreparation prep)
    {
        var warehouses = await _warehouseService.GetAllAsync();

        model.Preparation = prep;
        model.Warehouses = warehouses;
        model.ExpenseTypes = await _expenseTypeService.GetActiveAsync();

        if (model.WarehouseId <= 0 && warehouses.Count > 0)
        {
            var rawStore = warehouses.FirstOrDefault(w => w.Type == WarehouseType.RawMaterialStore)
                           ?? warehouses[0];
            model.WarehouseId = rawStore.Id;
        }

        if (model.ReceiptDate == default)
        {
            model.ReceiptDate = DateTime.Today;
        }

        var existingByPoLine = model.Lines.ToDictionary(l => l.PoLineId);
        model.Lines = prep.Lines
            .Select(line => existingByPoLine.TryGetValue(line.PoLineId, out var submitted)
                ? submitted
                : new PurchaseOrderReceiveLineViewModel
                {
                    PoLineId = line.PoLineId,
                    Qty = line.PendingQty,
                    UnitPrice = line.UnitPrice
                })
            .ToList();

        return model;
    }

    private async Task<bool> CanViewOrdersAsync() =>
        _workContext.UserId is { } userId
        && await _permissionService.AuthorizeAsync(userId, PermissionNames.PurchaseView);

    private async Task<bool> CanViewReceiptsAsync() =>
        _workContext.UserId is { } userId
        && (await _permissionService.AuthorizeAsync(userId, PermissionNames.PurchaseView)
            || await _permissionService.AuthorizeAsync(userId, PermissionNames.PurchaseReceive));

    private async Task<bool> CanViewCostAsync() =>
        _workContext.UserId is { } userId
        && (await _permissionService.AuthorizeAsync(userId, PermissionNames.PurchaseView)
            || await _permissionService.AuthorizeAsync(userId, PermissionNames.ReportsViewCost));

    private static List<PurchaseOrderLineInput> ToLineInputs(PurchaseOrderEditorViewModel model) =>
        model.Lines
            .Where(line => line.ItemId > 0 && line.UomId > 0 && line.Qty > 0)
            .Select(line => new PurchaseOrderLineInput(
                line.ItemId,
                line.UomId,
                line.Qty,
                line.UnitPrice,
                line.TaxPercent,
                line.UnitPricePkr))
            .ToList();

    private int? ParseFormInt(string key) =>
        int.TryParse(Request.Form[key], out var value) ? value : null;

    private void SetHeader(string title)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Purchase"), new(title) };
    }
}
