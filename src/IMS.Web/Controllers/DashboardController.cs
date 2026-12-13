using IMS.Core.Constants;
using IMS.Core.Interfaces;
using IMS.Service.Dashboard;
using IMS.Service.Security;
using IMS.Web.Authorization;
using IMS.Web.Models;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Web.Controllers;

[Authorize]
[HasPermission(PermissionNames.DashboardView)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DashboardController : Controller
{
    private readonly IDashboardService _dashboardService;
    private readonly IPermissionService _permissionService;
    private readonly IWorkContext _workContext;

    public DashboardController(
        IDashboardService dashboardService,
        IPermissionService permissionService,
        IWorkContext workContext)
    {
        _dashboardService = dashboardService;
        _permissionService = permissionService;
        _workContext = workContext;
    }

    /// <summary>
    /// Renders the lightweight dashboard shell immediately without running any business queries,
    /// so opening the dashboard never blocks navigation or slows down initial page render.
    /// Each widget then loads asynchronously through its own independent API endpoint below.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Dashboard";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItem> { new("Home"), new("Dashboard") };

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_workContext.UserId is { } userId)
        {
            var permissions = await _permissionService.GetUserPermissionsAsync(userId);
            allowed.UnionWith(permissions);
        }

        return View(new DashboardIndexViewModel
        {
            CanViewCost = allowed.Contains(PermissionNames.ReportsViewCost),
            CanViewSales = allowed.Contains(PermissionNames.SalesView),
            CanViewPurchase = allowed.Contains(PermissionNames.PurchaseView),
            CanViewInventory = allowed.Contains(PermissionNames.InventoryView),
            CanViewProduction = allowed.Contains(PermissionNames.ProductionView),
            CanManagePayments = allowed.Contains(PermissionNames.PaymentsManage),
            CanCreatePurchaseOrder = allowed.Contains(PermissionNames.PurchaseCreate)
        });
    }

    [HttpGet]
    public Task<IActionResult> SalesSummary(CancellationToken cancellationToken) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetSalesSummaryAsync(cancellationToken: ct),
            cancellationToken);

    [HttpGet]
    public Task<IActionResult> PurchaseSummary(CancellationToken cancellationToken) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetPurchaseSummaryAsync(cancellationToken: ct),
            cancellationToken);

    [HttpGet]
    public async Task<IActionResult> InventorySummary(CancellationToken cancellationToken)
    {
        var canViewCost = _workContext.UserId is { } userId
            && await _permissionService.AuthorizeAsync(userId, PermissionNames.ReportsViewCost);

        return await ExecuteWidgetAsync(
            ct => _dashboardService.GetInventorySummaryAsync(canViewCost, ct),
            cancellationToken);
    }

    [HttpGet]
    public Task<IActionResult> FinanceSummary(CancellationToken cancellationToken) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetFinanceSummaryAsync(ct),
            cancellationToken);

    [HttpGet]
    public Task<IActionResult> SalesVsPurchase(int months = 12, CancellationToken cancellationToken = default) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetSalesVsPurchaseTrendAsync(months, cancellationToken: ct),
            cancellationToken);

    [HttpGet]
    public Task<IActionResult> TopItems(int take = 10, int months = 12, CancellationToken cancellationToken = default) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetTopSellingItemsAsync(take, months, cancellationToken: ct),
            cancellationToken);

    [HttpGet]
    public Task<IActionResult> TopCustomers(int take = 5, int months = 12, CancellationToken cancellationToken = default) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetTopCustomersAsync(take, months, cancellationToken: ct),
            cancellationToken);

    [HttpGet]
    [HasPermission(PermissionNames.ReportsViewCost)]
    public Task<IActionResult> StockByCategory(CancellationToken cancellationToken) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetStockValueByCategoryAsync(ct),
            cancellationToken);

    [HttpGet]
    public Task<IActionResult> ProductionOutput(int months = 12, CancellationToken cancellationToken = default) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetProductionTrendAsync(months, cancellationToken: ct),
            cancellationToken);

    [HttpGet]
    public Task<IActionResult> LowStock(int take = 10, CancellationToken cancellationToken = default) =>
        ExecuteWidgetAsync(
            ct => _dashboardService.GetLowStockItemsAsync(take, ct),
            cancellationToken);

    private async Task<IActionResult> ExecuteWidgetAsync<T>(
        Func<CancellationToken, Task<T>> query,
        CancellationToken cancellationToken)
    {
        try
        {
            var data = await query(cancellationToken);
            return Json(data);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Browser navigated away or aborted the fetch; exit quietly without logging a false error.
            return new EmptyResult();
        }
    }
}
