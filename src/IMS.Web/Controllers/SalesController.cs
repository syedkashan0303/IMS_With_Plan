using IMS.Core.Constants;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.Interfaces;
using IMS.Service.Configuration;
using IMS.Service.Masters;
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
/// Sales module: sales orders (D9) and deliveries, invoices and customer payments (D10).
/// </summary>
[Authorize]
public class SalesController : Controller
{
    private readonly ISalesOrderService _orderService;
    private readonly IDeliveryService _deliveryService;
    private readonly IInvoiceService _invoiceService;
    private readonly ICustomerPaymentService _paymentService;
    private readonly IWarehouseService _warehouseService;
    private readonly ISettingService _settingService;
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public SalesController(
        ISalesOrderService orderService,
        IDeliveryService deliveryService,
        IInvoiceService invoiceService,
        ICustomerPaymentService paymentService,
        IWarehouseService warehouseService,
        ISettingService settingService,
        IPermissionService permissionService,
        IWorkContext workContext)
    {
        _orderService = orderService;
        _deliveryService = deliveryService;
        _invoiceService = invoiceService;
        _paymentService = paymentService;
        _warehouseService = warehouseService;
        _settingService = settingService;
        _permissionService = permissionService;
        _workContext = workContext;
    }

    // ---------------------------------------------------------------- sales orders

    [HttpGet]
    [Route("Sales/Orders")]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> Orders()
    {
        SetHeader("Sales Orders");

        var customers = await _orderService.GetCustomerOptionsAsync();

        return View(new SalesOrderListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search SO number, customer or remarks...",
                ClearUrl = Url.Action(nameof(Orders)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        Enum.GetValues<SalesOrderStatus>()
                            .Where(s => s != SalesOrderStatus.Draft)
                            .Select(s => new FilterOption(s.ToString(), s.DisplayName()))
                            .ToArray()),
                    new FilterSelect(
                        "ims-filter-customer",
                        "Customer",
                        "customerId",
                        customers.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> OrderList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var status = Request.Form["status"].ToString();

        var page = await _orderService.SearchAsync(new SalesOrderSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            CustomerId = ParseFormInt("customerId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<SalesOrderListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Sales/OrderCreate")]
    [HasPermission(PermissionNames.SalesCreate)]
    public async Task<IActionResult> OrderCreate()
    {
        SetHeader("New sales order");

        return View("OrderForm", await BuildEditorAsync(new SalesOrderEditorViewModel()));
    }

    [HttpPost]
    [Route("Sales/OrderCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesCreate)]
    public async Task<IActionResult> OrderCreate(SalesOrderEditorViewModel model)
    {
        SetHeader("New sales order");
        model.OrderDate = DateTime.Today;

        if (!ModelState.IsValid)
        {
            return View("OrderForm", await BuildEditorAsync(model));
        }

        try
        {
            var result = await _orderService.CreateAsync(
                model.CustomerId,
                model.OrderDate,
                model.DeliveryDate,
                model.Remarks,
                ToLineInputs(model),
                HttpContext.RequestAborted,
                model.OrderScope,
                model.Country,
                model.CurrencyCode,
                totalPkr: null,
                confirmerUserId: _workContext.UserId);

            TempData.ToastSuccess($"Sales order {result.SoNo} was saved.");

            return RedirectToAction(nameof(OrderDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("OrderForm", await BuildEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Sales/OrderEdit/{id:int}")]
    [HasPermission(PermissionNames.SalesCreate)]
    public async Task<IActionResult> OrderEdit(int id)
    {
        SetHeader("Edit sales order");

        var details = await _orderService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        var hasActiveDeliveries = details.DeliveryList.Any(d => d.Status != StockDocumentStatus.Cancelled);

        if (details.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Confirmed) || hasActiveDeliveries)
        {
            TempData.ToastError("Only an undelivered sales order can be edited.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        var isBaseCurrency = string.Equals(
            details.CurrencyCode,
            CurrencyCatalog.BaseCurrency,
            StringComparison.OrdinalIgnoreCase);

        var model = new SalesOrderEditorViewModel
        {
            Id = details.Id,
            CustomerId = details.CustomerId,
            OrderScope = details.OrderScope,
            Country = details.Country,
            CurrencyCode = details.CurrencyCode,
            OrderDate = details.OrderDate,
            DeliveryDate = details.DeliveryDate,
            Remarks = details.Remarks,
            Lines = details.Lines
                .Select(l => new SalesOrderLineEditViewModel
                {
                    ItemId = l.ItemId,
                    UomId = l.UomId,
                    Qty = l.Qty,
                    UnitPrice = isBaseCurrency ? l.UnitPrice : l.UnitPriceFc,
                    UnitPricePkr = isBaseCurrency ? null : l.UnitPrice,
                    DiscountPercent = l.DiscountPercent,
                    TaxPercent = l.TaxPercent
                })
                .ToList()
        };

        return View("OrderForm", await BuildEditorAsync(model));
    }

    [HttpPost]
    [Route("Sales/OrderEdit/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesCreate)]
    public async Task<IActionResult> OrderEdit(int id, SalesOrderEditorViewModel model)
    {
        SetHeader("Edit sales order");

        model.Id = id;

        var existing = await _orderService.GetAsync(id);
        if (existing is null)
        {
            return NotFound();
        }

        // OrderDate is locked to the original creation date and cannot be modified.
        model.OrderDate = existing.OrderDate;

        if (!ModelState.IsValid)
        {
            return View("OrderForm", await BuildEditorAsync(model));
        }

        try
        {
            var result = await _orderService.UpdateAsync(
                id,
                model.CustomerId,
                model.OrderDate,
                model.DeliveryDate,
                model.Remarks,
                ToLineInputs(model),
                HttpContext.RequestAborted,
                model.OrderScope,
                model.Country,
                model.CurrencyCode,
                totalPkr: null);

            TempData.ToastSuccess($"Sales order {result.SoNo} was updated.");

            return RedirectToAction(nameof(OrderDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("OrderForm", await BuildEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Sales/OrderDetails/{id:int}")]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> OrderDetails(int id)
    {
        var details = await _orderService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Sales order {details.SoNo}");

        return View(new SalesOrderDetailsViewModel { Details = details });
    }

    [HttpGet]
    [Route("Sales/OrderPrint/{id:int}")]
    [HasPermission(PermissionNames.SalesView)]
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

        return View(new SalesOrderPrintViewModel
        {
            Details = details,
            CompanyName = string.IsNullOrWhiteSpace(companyName) ? "Button Company" : companyName,
            CompanyAddress = companyAddress,
            CompanyPhone = companyPhone
        });
    }

    [HttpPost]
    [Route("Sales/OrderConfirm/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesConfirm)]
    public async Task<IActionResult> OrderConfirm(int id)
    {
        var userId = _workContext.UserId;

        if (userId is null)
        {
            return Forbid();
        }

        try
        {
            await _orderService.ConfirmAsync(id, userId.Value);
            TempData.ToastSuccess("The sales order was confirmed.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    [HttpPost]
    [Route("Sales/OrderCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesCancel)]
    public async Task<IActionResult> OrderCancel(int id)
    {
        try
        {
            await _orderService.CancelAsync(id);
            TempData.ToastSuccess("The sales order was cancelled.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(OrderDetails), new { id });
    }

    // ---------------------------------------------------------------- deliveries

    [HttpGet]
    [Route("Sales/Deliveries")]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> Deliveries()
    {
        SetHeader("Deliveries");

        var customers = await _orderService.GetCustomerOptionsAsync();

        return View(new DeliveryListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search delivery number, SO number, customer or remarks...",
                ClearUrl = Url.Action(nameof(Deliveries)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        new[]
                        {
                            new FilterOption(StockDocumentStatus.Posted.ToString(), StockDocumentStatus.Posted.DisplayName()),
                            new FilterOption(StockDocumentStatus.Cancelled.ToString(), StockDocumentStatus.Cancelled.DisplayName())
                        }),
                    new FilterSelect(
                        "ims-filter-customer",
                        "Customer",
                        "customerId",
                        customers.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> DeliveryList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var status = Request.Form["status"].ToString();

        var page = await _deliveryService.SearchAsync(new DeliverySearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            CustomerId = ParseFormInt("customerId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<DeliveryListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Sales/DeliveryCreate")]
    [HasPermission(PermissionNames.SalesDeliver)]
    public async Task<IActionResult> DeliveryCreate(int? soId)
    {
        if (soId.HasValue && soId.Value > 0)
        {
            return RedirectToAction(nameof(OrderDeliver), new { id = soId.Value });
        }

        SetHeader("Deliver sales order");

        var model = new SalesOrderDeliverViewModel
        {
            DeliverableOrders = await _deliveryService.GetDeliverableOrdersAsync()
        };

        return View("OrderDeliver", model);
    }

    [HttpGet]
    [Route("Sales/OrderDeliver/{id:int}")]
    [HasPermission(PermissionNames.SalesDeliver)]
    public async Task<IActionResult> OrderDeliver(int id)
    {
        var prep = await _deliveryService.GetPreparationAsync(id);

        if (prep is null)
        {
            return NotFound();
        }

        if (prep.Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered))
        {
            TempData.ToastError("Only a confirmed or partially delivered sales order can be delivered.");
            return RedirectToAction(nameof(OrderDetails), new { id });
        }

        SetHeader($"Deliver sales order {prep.SoNo}");

        var model = new SalesOrderDeliverViewModel
        {
            SoId = id,
            WarehouseId = prep.DefaultWarehouseId,
            Date = DateTime.Today < prep.OrderDate.Date ? prep.OrderDate.Date : DateTime.Today,
            Lines = prep.Lines
                .Select(l => new SalesOrderDeliverLineViewModel
                {
                    SoLineId = l.SoLineId,
                    Qty = l.PendingQty
                })
                .ToList()
        };

        return View("OrderDeliver", await BuildDeliverModelAsync(model, prep));
    }

    [HttpPost]
    [Route("Sales/OrderDeliver/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesDeliver)]
    public async Task<IActionResult> OrderDeliver(int id, SalesOrderDeliverViewModel model)
    {
        model.SoId = id;
        var prep = await _deliveryService.GetPreparationAsync(id);

        if (prep is null)
        {
            return NotFound();
        }

        SetHeader($"Deliver sales order {prep.SoNo}");

        if (!ModelState.IsValid)
        {
            return View("OrderDeliver", await BuildDeliverModelAsync(model, prep));
        }

        try
        {
            var inputs = model.Lines
                .Select(l => new DeliveryLineInput(l.SoLineId, l.Qty))
                .ToList();

            var result = await _deliveryService.PostFromSoAsync(
                id,
                model.WarehouseId,
                model.Date,
                model.VehicleNo,
                model.Remarks,
                inputs);

            var statusText = result.SoStatus.DisplayName();
            TempData.ToastSuccess(
                $"Delivery {result.DeliveryNo} was posted. Sales order status: {statusText}.");

            return RedirectToAction(nameof(DeliveryDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("OrderDeliver", await BuildDeliverModelAsync(model, prep));
        }
    }

    [HttpGet]
    [Route("Sales/DeliveryDetails/{id:int}")]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> DeliveryDetails(int id)
    {
        var details = await _deliveryService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Delivery {details.DeliveryNo}");

        return View(new DeliveryDetailsViewModel
        {
            Details = details,
            ShowCost = await CanViewCostAsync()
        });
    }

    [HttpPost]
    [Route("Sales/DeliveryCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesCancel)]
    public async Task<IActionResult> DeliveryCancel(int id)
    {
        try
        {
            await _deliveryService.CancelAsync(id);
            TempData.ToastSuccess("The delivery was cancelled and stock was returned.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(DeliveryDetails), new { id });
    }

    // ---------------------------------------------------------------- invoices

    [HttpGet]
    [Route("Sales/Invoices")]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> Invoices()
    {
        SetHeader("Invoices");

        var customers = await _orderService.GetCustomerOptionsAsync();

        return View(new InvoiceListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search invoice number, delivery, SO number or customer...",
                ClearUrl = Url.Action(nameof(Invoices)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-status",
                        "Status",
                        "status",
                        Enum.GetValues<InvoiceStatus>()
                            .Select(s => new FilterOption(s.ToString(), s.DisplayName()))
                            .ToArray()),
                    new FilterSelect(
                        "ims-filter-customer",
                        "Customer",
                        "customerId",
                        customers.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray())
                }
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> InvoiceList()
    {
        var request = DataTableRequest.FromRequest(Request);
        var status = Request.Form["status"].ToString();

        var page = await _invoiceService.SearchAsync(new InvoiceSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            Status = string.IsNullOrWhiteSpace(status) ? null : status,
            CustomerId = ParseFormInt("customerId"),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<InvoiceListRow>.Create(request.Draw, page.TotalCount, page.ToList()));
    }

    [HttpGet]
    [Route("Sales/InvoiceCreate")]
    [HasPermission(PermissionNames.SalesInvoice)]
    public async Task<IActionResult> InvoiceCreate(int? deliveryId)
    {
        SetHeader("New invoice");

        var model = new InvoiceCreateViewModel
        {
            DeliveryId = deliveryId ?? 0,
            Deliveries = await _invoiceService.GetInvoiceableDeliveriesAsync()
        };

        return View("InvoiceCreate", model);
    }

    [HttpPost]
    [Route("Sales/InvoiceCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesInvoice)]
    public async Task<IActionResult> InvoiceCreate(InvoiceCreateViewModel model)
    {
        SetHeader("New invoice");

        if (model.DeliveryId <= 0)
        {
            ModelState.AddModelError(nameof(model.DeliveryId), "Select a delivery to invoice.");
        }

        if (!ModelState.IsValid)
        {
            model.Deliveries = await _invoiceService.GetInvoiceableDeliveriesAsync();
            return View("InvoiceCreate", model);
        }

        try
        {
            var result = await _invoiceService.CreateFromDeliveryAsync(
                model.DeliveryId,
                model.Date,
                model.Remarks);

            TempData.ToastSuccess($"Invoice {result.InvoiceNo} was created.");
            return RedirectToAction(nameof(InvoiceDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            model.Deliveries = await _invoiceService.GetInvoiceableDeliveriesAsync();
            return View("InvoiceCreate", model);
        }
    }

    /// <summary>One-click invoice from a delivery, with today's date (plan §8.5).</summary>
    [HttpPost]
    [Route("Sales/InvoiceFromDelivery/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesInvoice)]
    public async Task<IActionResult> InvoiceFromDelivery(int id)
    {
        try
        {
            var date = DateTime.Today;
            var delivery = await _deliveryService.GetAsync(id);

            if (delivery is not null && date.Date < delivery.Date.Date)
            {
                date = delivery.Date.Date;
            }

            var result = await _invoiceService.CreateFromDeliveryAsync(id, date, null);

            TempData.ToastSuccess($"Invoice {result.InvoiceNo} was created.");
            return RedirectToAction(nameof(InvoiceDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
            return RedirectToAction(nameof(DeliveryDetails), new { id });
        }
    }

    [HttpGet]
    [Route("Sales/InvoiceDetails/{id:int}")]
    [HasPermission(PermissionNames.SalesView)]
    public async Task<IActionResult> InvoiceDetails(int id)
    {
        var details = await _invoiceService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Invoice {details.InvoiceNo}");

        return View(new InvoiceDetailsViewModel
        {
            Details = details,
            ShowCost = await CanViewCostAsync(),
            NewPayment = new InvoiceInstallmentInputViewModel
            {
                Date = DateTime.Today,
                Amount = details.Outstanding > 0m ? details.Outstanding : 0m
            }
        });
    }

    [HttpPost]
    [Route("Sales/InvoiceAddPayment/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> InvoiceAddPayment(
        int id,
        [Bind(Prefix = "NewPayment")] InvoiceInstallmentInputViewModel newPayment)
    {
        var details = await _invoiceService.GetAsync(id);
        if (details is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            SetHeader($"Invoice {details.InvoiceNo}");
            return View("InvoiceDetails", new InvoiceDetailsViewModel
            {
                Details = details,
                ShowCost = await CanViewCostAsync(),
                NewPayment = newPayment
            });
        }

        try
        {
            var result = await _paymentService.CreateAsync(
                details.CustomerId,
                newPayment.Date,
                newPayment.Amount,
                newPayment.Method,
                newPayment.RefNo,
                newPayment.Remarks,
                new[] { new CustomerPaymentAllocationInput(details.Id, newPayment.Amount) },
                HttpContext.RequestAborted,
                newPayment.NextPaymentDate);

            var remaining = decimal.Round(details.Outstanding - result.Amount, 2);
            var message = remaining > 0m
                ? $"Partial payment {result.PayNo} ({result.Amount:#,##0.00}) recorded. Remaining balance: {remaining:#,##0.00}."
                : $"Payment {result.PayNo} ({result.Amount:#,##0.00}) recorded. Invoice {details.InvoiceNo} is now paid.";
            TempData.ToastSuccess(message);

            return RedirectToAction(nameof(InvoiceDetails), new { id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            SetHeader($"Invoice {details.InvoiceNo}");
            return View("InvoiceDetails", new InvoiceDetailsViewModel
            {
                Details = details,
                ShowCost = await CanViewCostAsync(),
                NewPayment = newPayment
            });
        }
    }

    [HttpPost]
    [Route("Sales/InvoiceCancelPayment/{paymentId:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> InvoiceCancelPayment(int paymentId, int invoiceId)
    {
        try
        {
            await _paymentService.CancelAsync(paymentId);
            TempData.ToastSuccess("The payment installment was cancelled and the invoice balance was restored.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id = invoiceId });
    }

    [HttpPost]
    [Route("Sales/InvoiceCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.SalesCancel)]
    public async Task<IActionResult> InvoiceCancel(int id)
    {
        try
        {
            await _invoiceService.CancelAsync(id);
            TempData.ToastSuccess("The invoice was cancelled.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(InvoiceDetails), new { id });
    }

    // ---------------------------------------------------------------- customer payments

    [HttpGet]
    [Route("Sales/Payments")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> Payments()
    {
        SetHeader("Customer Payments");

        var customers = await _orderService.GetCustomerOptionsAsync();

        return View(new CustomerPaymentListViewModel
        {
            Filter = new FilterBarModel
            {
                Placeholder = "Search payment number, customer or reference...",
                ClearUrl = Url.Action(nameof(Payments)),
                Selects = new[]
                {
                    new FilterSelect(
                        "ims-filter-customer",
                        "Customer",
                        "customerId",
                        customers.Select(c => new FilterOption(c.Id.ToString(), c.Name)).ToArray()),
                    new FilterSelect(
                        "ims-filter-method",
                        "Method",
                        "method",
                        Enum.GetValues<PaymentMethod>()
                            .Select(m => new FilterOption(m.ToString(), m.DisplayName()))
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
        var method = Request.Form["method"].ToString();

        var page = await _paymentService.SearchAsync(new CustomerPaymentSearchQuery
        {
            Search = string.IsNullOrWhiteSpace(request.SearchValue) ? null : request.SearchValue,
            CustomerId = ParseFormInt("customerId"),
            Method = string.IsNullOrWhiteSpace(method) ? null : method,
            PageIndex = request.PageIndex,
            PageSize = request.PageSize,
            SortColumn = request.SortColumn,
            SortDirection = request.SortDirection
        });

        return Json(DataTableResponse<CustomerPaymentListRow>.Create(
            request.Draw,
            page.TotalCount,
            page.ToList()));
    }

    [HttpGet]
    [Route("Sales/PaymentCreate")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCreate(int? customerId, int? invoiceId)
    {
        SetHeader("New customer payment");

        var model = new CustomerPaymentEditorViewModel
        {
            CustomerId = customerId ?? 0
        };

        if (invoiceId is > 0)
        {
            var invoice = await _invoiceService.GetAsync(invoiceId.Value);

            if (invoice is not null
                && invoice.Status != InvoiceStatus.Cancelled
                && invoice.Outstanding > 0m)
            {
                if (model.CustomerId <= 0)
                {
                    model.CustomerId = invoice.CustomerId;
                }

                // Opened from an invoice: pre-fill the amount and its allocation.
                if (model.Amount <= 0m && model.CustomerId == invoice.CustomerId)
                {
                    model.Amount = invoice.Outstanding;
                    model.Allocations.Add(new CustomerPaymentAllocationEditViewModel
                    {
                        InvoiceId = invoice.Id,
                        Amount = invoice.Outstanding
                    });
                }
            }
        }

        return View(await BuildPaymentEditorAsync(model));
    }

    [HttpPost]
    [Route("Sales/PaymentCreate")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCreate(CustomerPaymentEditorViewModel model)
    {
        SetHeader("New customer payment");

        if (!ModelState.IsValid)
        {
            return View(await BuildPaymentEditorAsync(model));
        }

        try
        {
            var result = await _paymentService.CreateAsync(
                model.CustomerId,
                model.Date,
                model.Amount,
                model.Method,
                model.RefNo,
                model.Remarks,
                model.Allocations
                    .Where(a => a.InvoiceId > 0 && a.Amount > 0m)
                    .Select(a => new CustomerPaymentAllocationInput(a.InvoiceId, a.Amount))
                    .ToList(),
                HttpContext.RequestAborted,
                model.NextPaymentDate);

            TempData.ToastSuccess($"Customer payment {result.PayNo} was saved.");
            return RedirectToAction(nameof(PaymentDetails), new { id = result.Id });
        }
        catch (BusinessException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(await BuildPaymentEditorAsync(model));
        }
    }

    [HttpGet]
    [Route("Sales/PaymentDetails/{id:int}")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentDetails(int id)
    {
        var details = await _paymentService.GetAsync(id);

        if (details is null)
        {
            return NotFound();
        }

        SetHeader($"Customer payment {details.PayNo}");

        return View(new CustomerPaymentDetailsViewModel { Details = details });
    }

    [HttpPost]
    [Route("Sales/PaymentCancel/{id:int}")]
    [ValidateAntiForgeryToken]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> PaymentCancel(int id)
    {
        try
        {
            await _paymentService.CancelAsync(id);
            TempData.ToastSuccess("The customer payment was cancelled and its allocations were reversed.");
        }
        catch (BusinessException exception)
        {
            TempData.ToastError(exception.Message);
        }

        return RedirectToAction(nameof(PaymentDetails), new { id });
    }

    [HttpGet]
    [Route("Sales/CustomerLedger")]
    [HasPermission(PermissionNames.PaymentsManage)]
    public async Task<IActionResult> CustomerLedger(int? customerId, DateTime? from, DateTime? to)
    {
        SetHeader("Customer Ledger");

        var customers = await _orderService.GetCustomerOptionsAsync();
        CustomerLedgerPage? page = null;

        if (customerId is > 0)
        {
            try
            {
                page = await _paymentService.GetLedgerAsync(new CustomerLedgerQuery
                {
                    CustomerId = customerId.Value,
                    From = from,
                    To = to
                });
            }
            catch (BusinessException exception)
            {
                ViewData["LedgerError"] = exception.Message;
            }
        }

        return View(new CustomerLedgerViewModel
        {
            CustomerId = customerId ?? 0,
            From = from,
            To = to,
            Customers = customers,
            Page = page
        });
    }

    // ---------------------------------------------------------------- helpers

    private async Task<CustomerPaymentEditorViewModel> BuildPaymentEditorAsync(
        CustomerPaymentEditorViewModel model)
    {
        model.Customers = await _orderService.GetCustomerOptionsAsync();

        if (model.Date == default)
        {
            model.Date = DateTime.Today;
        }

        if (model.CustomerId > 0)
        {
            model.OutstandingInvoices = await _paymentService.GetOutstandingInvoicesAsync(model.CustomerId);
        }

        return model;
    }

    private async Task<SalesOrderEditorViewModel> BuildEditorAsync(SalesOrderEditorViewModel model)
    {
        model.Customers = await _orderService.GetCustomerOptionsAsync(model.Id > 0 ? model.Id : null);
        model.Items = await _orderService.GetItemOptionsAsync(model.Id > 0 ? model.Id : null);

        if (model.DefaultTaxPercent == 0)
        {
            model.DefaultTaxPercent = await _settingService.GetDecimalAsync(
                SettingNames.DefaultTaxPercent);
        }

        if (model.OrderDate == default)
        {
            model.OrderDate = DateTime.Today;
        }

        return model;
    }

    private async Task<SalesOrderDeliverViewModel> BuildDeliverModelAsync(
        SalesOrderDeliverViewModel model,
        SoDeliveryPreparation prep)
    {
        var warehouses = await _warehouseService.GetAllAsync();

        model.Preparation = prep;
        model.Warehouses = warehouses;

        if (model.WarehouseId <= 0 && warehouses.Count > 0)
        {
            var finishedGoods = warehouses.FirstOrDefault(w => w.Type == WarehouseType.FinishedGoods)
                                ?? warehouses[0];
            model.WarehouseId = finishedGoods.Id;
        }

        if (model.Date == default)
        {
            model.Date = DateTime.Today;
        }

        var existingBySoLine = model.Lines
            .GroupBy(l => l.SoLineId)
            .ToDictionary(g => g.Key, g => g.First());

        model.Lines = prep.Lines
            .Select(line => existingBySoLine.TryGetValue(line.SoLineId, out var submitted)
                ? submitted
                : new SalesOrderDeliverLineViewModel
                {
                    SoLineId = line.SoLineId,
                    Qty = line.PendingQty
                })
            .ToList();

        return model;
    }

    private async Task<bool> CanViewCostAsync() =>
        _workContext.UserId is { } userId
        && (await _permissionService.AuthorizeAsync(userId, PermissionNames.SalesView)
            || await _permissionService.AuthorizeAsync(userId, PermissionNames.ReportsViewCost));

    private static List<SalesOrderLineInput> ToLineInputs(SalesOrderEditorViewModel model) =>
        model.Lines
            .Where(line => line.ItemId > 0 && line.UomId > 0 && line.Qty > 0)
            .Select(line => new SalesOrderLineInput(
                line.ItemId,
                line.UomId,
                line.Qty,
                line.UnitPrice,
                line.DiscountPercent,
                line.TaxPercent,
                line.UnitPricePkr))
            .ToList();

    private int? ParseFormInt(string key) =>
        int.TryParse(Request.Form[key], out var value) ? value : null;

    private void SetHeader(string title)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home", "/"), new("Sales"), new(title) };
    }
}
