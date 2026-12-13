using System.Reflection;
using IMS.Core.Constants;
using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Production;
using IMS.Core.Domain.Purchase;
using IMS.Core.Domain.Sales;
using IMS.Core.Domain.Security;
using IMS.Core.Enums;
using IMS.Core.Interfaces;
using IMS.Service.Dashboard;
using IMS.Service.Inventory;
using IMS.Service.Security;
using IMS.Tests.Infrastructure;
using IMS.Web.Authorization;
using IMS.Web.Controllers;
using IMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace IMS.Tests;

[Collection(StockPostgresCollection.Name)]
public class DashboardTests
{
    private readonly StockPostgresFixture _database;

    public DashboardTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Sales_and_purchase_summaries_trends_top_items_and_customers_aggregate_on_postgres()
    {
        using var db = _database.CreateContext();
        var token = StockTestData.Token();

        // Isolated future window so rows from other tests do not collide with date-windowed metrics.
        var asOf = new DateTime(2097, 8, 15);
        var prevMonth = new DateTime(2097, 7, 10);

        var finishedItem = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var rawItem = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var customer = new Customer
        {
            Code = $"CUS-{token}",
            Name = $"Customer {token}",
            IsActive = true
        };
        var supplier = new Supplier
        {
            Code = $"SUP-{token}",
            Name = $"Supplier {token}",
            IsActive = true
        };
        db.Customers.Add(customer);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();

        var baselineService = new DashboardService(db, new InventoryReportService(db));
        var beforeSales = await baselineService.GetSalesSummaryAsync(asOf);
        var beforePurchases = await baselineService.GetPurchaseSummaryAsync(asOf);

        var soPending = new SalesOrder
        {
            SoNo = $"SO-P-{token}",
            CustomerId = customer.Id,
            OrderDate = asOf,
            Status = SalesOrderStatus.Confirmed,
            Total = 1500m,
            TotalFc = 1500m
        };
        var soLine = new SalesOrderLine
        {
            So = soPending,
            ItemId = finishedItem.Id,
            UomId = finishedItem.BaseUomId,
            Qty = 150m,
            QtyBase = 150m,
            UnitPrice = 10m,
            UnitPriceFc = 10m,
            LineTotal = 1500m,
            LineTotalFc = 1500m
        };
        db.SalesOrders.Add(soPending);
        db.SalesOrderLines.Add(soLine);
        await db.SaveChangesAsync();

        var delivery = new Delivery
        {
            DeliveryNo = $"DEL-{token}",
            SoId = soPending.Id,
            CustomerId = customer.Id,
            WarehouseId = warehouse.Id,
            Date = asOf,
            Status = StockDocumentStatus.Posted
        };
        var deliveryLine = new DeliveryLine
        {
            Delivery = delivery,
            SoLineId = soLine.Id,
            ItemId = finishedItem.Id,
            UomId = finishedItem.BaseUomId,
            Qty = 100m,
            QtyBase = 100m,
            CostAtSale = 5m
        };
        db.Deliveries.Add(delivery);
        db.DeliveryLines.Add(deliveryLine);
        await db.SaveChangesAsync();

        var invToday = new Invoice
        {
            InvoiceNo = $"INV-1-{token}",
            DeliveryId = delivery.Id,
            SoId = soPending.Id,
            CustomerId = customer.Id,
            Date = asOf,
            DueDate = asOf.AddDays(30),
            SubTotal = 1000m,
            TaxTotal = 180m,
            Total = 1180m,
            TotalFc = 1180m,
            Status = InvoiceStatus.Unpaid
        };
        invToday.Lines.Add(new InvoiceLine
        {
            DeliveryLineId = deliveryLine.Id,
            ItemId = finishedItem.Id,
            UomId = finishedItem.BaseUomId,
            Qty = 100m,
            QtyBase = 100m,
            UnitPrice = 10m,
            UnitPriceFc = 10m,
            LineTotal = 1000m,
            LineTotalFc = 1000m,
            CostAtSale = 5m,
            LineCost = 500m
        });

        var invEarlierInMonth = new Invoice
        {
            InvoiceNo = $"INV-2-{token}",
            DeliveryId = delivery.Id,
            SoId = soPending.Id,
            CustomerId = customer.Id,
            Date = new DateTime(2097, 8, 3),
            DueDate = asOf.AddDays(30),
            SubTotal = 500m,
            Total = 500m,
            TotalFc = 500m,
            Status = InvoiceStatus.Paid,
            PaidAmount = 500m
        };

        // Cancelled invoice must be ignored everywhere.
        var invCancelled = new Invoice
        {
            InvoiceNo = $"INV-C-{token}",
            DeliveryId = delivery.Id,
            SoId = soPending.Id,
            CustomerId = customer.Id,
            Date = asOf,
            DueDate = asOf.AddDays(30),
            Total = 9999m,
            TotalFc = 9999m,
            Status = InvoiceStatus.Cancelled
        };

        db.Invoices.AddRange(invToday, invEarlierInMonth, invCancelled);

        var poPending = new PurchaseOrder
        {
            PoNo = $"PO-P-{token}",
            SupplierId = supplier.Id,
            OrderDate = asOf,
            Status = PurchaseOrderStatus.Approved,
            Total = 800m,
            TotalFc = 800m
        };
        db.PurchaseOrders.Add(poPending);
        await db.SaveChangesAsync();

        var grnToday = new GoodsReceipt
        {
            GrnNo = $"GRN-1-{token}",
            PoId = poPending.Id,
            SupplierId = supplier.Id,
            WarehouseId = warehouse.Id,
            ReceiptDate = asOf,
            SubTotal = 600m,
            Total = 600m,
            TotalFc = 600m,
            Status = GoodsReceiptStatus.Posted
        };
        grnToday.Lines.Add(new GoodsReceiptLine
        {
            ItemId = rawItem.Id,
            UomId = rawItem.BaseUomId,
            Qty = 20m,
            QtyBase = 20m,
            UnitPrice = 30m,
            UnitCostBase = 30m,
            LandedUnitCost = 30m,
            LineTotal = 600m
        });

        var grnPrevMonth = new GoodsReceipt
        {
            GrnNo = $"GRN-2-{token}",
            PoId = poPending.Id,
            SupplierId = supplier.Id,
            WarehouseId = warehouse.Id,
            ReceiptDate = prevMonth,
            SubTotal = 400m,
            Total = 400m,
            TotalFc = 400m,
            Status = GoodsReceiptStatus.Posted
        };

        var grnCancelled = new GoodsReceipt
        {
            GrnNo = $"GRN-C-{token}",
            PoId = poPending.Id,
            SupplierId = supplier.Id,
            WarehouseId = warehouse.Id,
            ReceiptDate = asOf,
            Total = 8888m,
            TotalFc = 8888m,
            Status = GoodsReceiptStatus.Cancelled
        };

        db.GoodsReceipts.AddRange(grnToday, grnPrevMonth, grnCancelled);
        await db.SaveChangesAsync();

        var service = new DashboardService(db, new InventoryReportService(db));

        var sales = await service.GetSalesSummaryAsync(asOf);
        Assert.Equal(1180m, sales.SalesToday - beforeSales.SalesToday);
        Assert.Equal(1, sales.InvoicesTodayCount - beforeSales.InvoicesTodayCount);
        Assert.Equal(1680m, sales.SalesThisMonth - beforeSales.SalesThisMonth);
        Assert.Equal(2, sales.InvoicesThisMonthCount - beforeSales.InvoicesThisMonthCount);
        Assert.Equal(1, sales.PendingSalesOrdersCount - beforeSales.PendingSalesOrdersCount);

        var purchases = await service.GetPurchaseSummaryAsync(asOf);
        Assert.Equal(600m, purchases.PurchasesToday - beforePurchases.PurchasesToday);
        Assert.Equal(1, purchases.GrnsTodayCount - beforePurchases.GrnsTodayCount);
        Assert.Equal(600m, purchases.PurchasesThisMonth - beforePurchases.PurchasesThisMonth);
        Assert.Equal(1, purchases.GrnsThisMonthCount - beforePurchases.GrnsThisMonthCount);
        Assert.Equal(1, purchases.PendingPurchaseOrdersCount - beforePurchases.PendingPurchaseOrdersCount);

        var trend = await service.GetSalesVsPurchaseTrendAsync(12, asOf);
        Assert.Equal(12, trend.Count);
        var augPoint = trend.Single(p => p.Label == "Aug 2097");
        var julPoint = trend.Single(p => p.Label == "Jul 2097");
        Assert.Equal(1680m, augPoint.Sales);
        Assert.Equal(600m, augPoint.Purchases);
        Assert.Equal(400m, julPoint.Purchases);

        var topItems = await service.GetTopSellingItemsAsync(10, 12, asOf);
        var topItem = Assert.Single(topItems, r => r.ItemId == finishedItem.Id);
        Assert.Equal(100m, topItem.QtySoldBase);
        Assert.Equal(1000m, topItem.SalesAmount);

        var topCustomers = await service.GetTopCustomersAsync(5, 12, asOf);
        var topCustomer = Assert.Single(topCustomers, r => r.CustomerId == customer.Id);
        Assert.Equal(2, topCustomer.InvoiceCount);
        Assert.Equal(1680m, topCustomer.TotalSales);
    }

    [Fact]
    public async Task Inventory_summary_and_category_valuation_gate_cost_and_aggregate_correctly()
    {
        using var db = _database.CreateContext();
        var service = new DashboardService(db, new InventoryReportService(db));

        var beforeWithCost = await service.GetInventorySummaryAsync(includeCost: true);

        var category = new ItemCategory { Name = $"DashCat-{StockTestData.Token()}" };
        db.ItemCategories.Add(category);
        await db.SaveChangesAsync();

        var item = await StockTestData.CreateItemAsync(db);
        item.CategoryId = category.Id;
        item.ReorderLevel = 50m;
        item.ReorderQty = 100m;
        await db.SaveChangesAsync();

        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        db.StockBalances.Add(new StockBalance
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            QtyOnHand = 20m,
            AvgCost = 12.5m
        });
        await db.SaveChangesAsync();

        var withCost = await service.GetInventorySummaryAsync(includeCost: true);
        Assert.True(withCost.CanViewCost);
        Assert.NotNull(withCost.StockValue);
        Assert.Equal(250m, withCost.StockValue!.Value - (beforeWithCost.StockValue ?? 0m));
        Assert.Equal(1, withCost.LowStockCount - beforeWithCost.LowStockCount);

        var withoutCost = await service.GetInventorySummaryAsync(includeCost: false);
        Assert.False(withoutCost.CanViewCost);
        Assert.Null(withoutCost.StockValue);

        var byCategory = await service.GetStockValueByCategoryAsync();
        var catRow = Assert.Single(byCategory, c => c.CategoryId == category.Id);
        Assert.Equal(category.Name, catRow.Category);
        Assert.Equal(1, catRow.ItemCount);
        Assert.Equal(250m, catRow.Value);

        var lowStock = await service.GetLowStockItemsAsync(25);
        Assert.NotNull(lowStock);
    }

    [Fact]
    public async Task Finance_summary_computes_receivables_and_payables_without_double_counting()
    {
        using var db = _database.CreateContext();
        var token = StockTestData.Token();
        var service = new DashboardService(db, new InventoryReportService(db));

        var before = await service.GetFinanceSummaryAsync();

        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var customer = new Customer
        {
            Code = $"FCUS-{token}",
            Name = $"Finance Customer {token}",
            OpeningBalance = 1000m,
            IsActive = true
        };
        var supplier = new Supplier
        {
            Code = $"FSUP-{token}",
            Name = $"Finance Supplier {token}",
            OpeningBalance = 500m,
            IsActive = true
        };
        db.Customers.Add(customer);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();

        var so = new SalesOrder
        {
            SoNo = $"FSO-{token}",
            CustomerId = customer.Id,
            OrderDate = DateTime.Today,
            Status = SalesOrderStatus.Invoiced,
            Total = 2000m,
            TotalFc = 2000m
        };
        db.SalesOrders.Add(so);
        await db.SaveChangesAsync();

        var delivery = new Delivery
        {
            DeliveryNo = $"FDEL-{token}",
            SoId = so.Id,
            CustomerId = customer.Id,
            WarehouseId = warehouse.Id,
            Date = DateTime.Today,
            Status = StockDocumentStatus.Posted
        };
        db.Deliveries.Add(delivery);
        await db.SaveChangesAsync();

        db.Invoices.Add(new Invoice
        {
            InvoiceNo = $"FINV-{token}",
            DeliveryId = delivery.Id,
            SoId = so.Id,
            CustomerId = customer.Id,
            Date = DateTime.Today,
            DueDate = DateTime.Today.AddDays(15),
            Total = 2000m,
            TotalFc = 2000m,
            PaidAmount = 600m,
            Status = InvoiceStatus.Partial
        });

        var po = new PurchaseOrder
        {
            PoNo = $"FPO-{token}",
            SupplierId = supplier.Id,
            OrderDate = DateTime.Today,
            Status = PurchaseOrderStatus.Received,
            Total = 3000m,
            TotalFc = 3000m
        };
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync();

        db.PurchaseOrderPayments.Add(new PurchaseOrderPayment
        {
            PoId = po.Id,
            SupplierId = supplier.Id,
            OrderAmount = 3000m,
            SupplierExpenseAmount = 200m,
            TotalAmount = 3200m,
            PaidAmount = 1200m,
            Status = SupplierPaymentStatus.PartiallyPaid
        });

        // GRN tied to the same PO must NOT be double-counted alongside PurchaseOrderPayment.
        db.GoodsReceipts.Add(new GoodsReceipt
        {
            GrnNo = $"FGRN-{token}",
            PoId = po.Id,
            SupplierId = supplier.Id,
            WarehouseId = warehouse.Id,
            ReceiptDate = DateTime.Today,
            Total = 3200m,
            TotalFc = 3200m,
            Status = GoodsReceiptStatus.Posted
        });

        await db.SaveChangesAsync();

        var after = await service.GetFinanceSummaryAsync();

        // Receivable delta = 1000 opening + (2000 - 600) unpaid invoice = 2400.
        Assert.Equal(2400m, after.TotalReceivable - before.TotalReceivable);
        Assert.Equal(1, after.OpenInvoicesCount - before.OpenInvoicesCount);

        // Payable delta = 500 opening + (3200 - 1200) PO remaining = 2500 (no GRN double-count).
        Assert.Equal(2500m, after.TotalPayable - before.TotalPayable);
        Assert.Equal(1, after.OpenPayablesCount - before.OpenPayablesCount);
    }

    [Fact]
    public async Task Production_trend_computes_good_output_scrap_percentage_and_active_floor_count()
    {
        using var db = _database.CreateContext();
        var token = StockTestData.Token();
        var asOf = new DateTime(2098, 5, 20);

        var service = new DashboardService(db, new InventoryReportService(db));
        var before = await service.GetProductionTrendAsync(12, asOf);

        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var bom = new BillOfMaterials
        {
            BomCode = $"BOM-{token}",
            FinishedItemId = item.Id,
            Version = 1,
            OutputQtyBase = 1000m,
            IsActive = true,
            EffectiveFrom = asOf
        };
        db.BillOfMaterials.Add(bom);
        await db.SaveChangesAsync();

        db.ProductionOrders.AddRange(
            new ProductionOrder
            {
                ProdNo = $"PRD-1-{token}",
                OrderDate = asOf,
                FinishedItemId = item.Id,
                BomId = bom.Id,
                PlannedQtyBase = 1000m,
                GoodQtyBase = 900m,
                ScrapQtyBase = 100m,
                SourceWarehouseId = warehouse.Id,
                OutputWarehouseId = warehouse.Id,
                Status = ProductionOrderStatus.Completed
            },
            new ProductionOrder
            {
                ProdNo = $"PRD-2-{token}",
                OrderDate = asOf,
                FinishedItemId = item.Id,
                BomId = bom.Id,
                PlannedQtyBase = 500m,
                SourceWarehouseId = warehouse.Id,
                OutputWarehouseId = warehouse.Id,
                Status = ProductionOrderStatus.InProgress
            });
        await db.SaveChangesAsync();

        var after = await service.GetProductionTrendAsync(12, asOf);
        Assert.Equal(1, after.ActiveOrdersCount - before.ActiveOrdersCount);

        var mayPoint = after.Points.Single(p => p.Label == "May 2098");
        Assert.Equal(900m, mayPoint.GoodQty);
        Assert.Equal(100m, mayPoint.ScrapQty);
        Assert.Equal(10m, mayPoint.ScrapPercent);
        Assert.Equal(1, mayPoint.CompletedOrders);
    }

    [Fact]
    public async Task Controller_Index_never_queries_dashboard_service_and_gates_cost_permissions()
    {
        var throwingService = new ThrowingDashboardService();

        var viewerPermissions = new StubPermissionService(
            PermissionNames.DashboardView,
            PermissionNames.InventoryView);
        var viewerController = new DashboardController(
            throwingService,
            viewerPermissions,
            new StubWorkContext(42));

        var viewerResult = Assert.IsType<ViewResult>(await viewerController.Index());
        var viewerModel = Assert.IsType<DashboardIndexViewModel>(viewerResult.Model);
        Assert.False(viewerModel.CanViewCost);
        Assert.True(viewerModel.CanViewInventory);
        Assert.False(viewerModel.CanViewSales);

        var managerPermissions = new StubPermissionService(
            PermissionNames.DashboardView,
            PermissionNames.ReportsViewCost,
            PermissionNames.SalesView);
        var managerController = new DashboardController(
            throwingService,
            managerPermissions,
            new StubWorkContext(7));

        var managerResult = Assert.IsType<ViewResult>(await managerController.Index());
        var managerModel = Assert.IsType<DashboardIndexViewModel>(managerResult.Model);
        Assert.True(managerModel.CanViewCost);
        Assert.True(managerModel.CanViewSales);

        // StockByCategory endpoint must enforce Reports.ViewCost at the server boundary.
        var method = typeof(DashboardController).GetMethod(nameof(DashboardController.StockByCategory));
        Assert.NotNull(method);
        var attr = method!.GetCustomAttribute<HasPermissionAttribute>();
        Assert.NotNull(attr);
        Assert.Equal(PermissionNames.ReportsViewCost, attr!.Permission);
    }

    [Fact]
    public async Task Controller_aborted_widget_request_returns_EmptyResult_without_throwing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var controller = new DashboardController(
            new CancelledDashboardService(),
            new StubPermissionService(PermissionNames.DashboardView),
            new StubWorkContext(1));

        var result = await controller.SalesSummary(cts.Token);
        Assert.IsType<EmptyResult>(result);
    }

    private sealed class StubWorkContext : IWorkContext
    {
        public StubWorkContext(int? userId) => UserId = userId;
        public int? UserId { get; }
        public string? UserName => "test.user";
        public string? IpAddress => "127.0.0.1";
        public string? UserAgent => "xUnit";
        public bool IsAuthenticated => UserId.HasValue;
    }

    private sealed class StubPermissionService : IPermissionService
    {
        private readonly HashSet<string> _permissions;

        public StubPermissionService(params string[] permissions) =>
            _permissions = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlyList<Permission>> GetAllAsync() =>
            Task.FromResult<IReadOnlyList<Permission>>(Array.Empty<Permission>());

        public Task<IReadOnlyList<PermissionGroup>> GetGroupsAsync() =>
            Task.FromResult<IReadOnlyList<PermissionGroup>>(Array.Empty<PermissionGroup>());

        public Task<IReadOnlyList<string>> GetRolePermissionsAsync(int roleId) =>
            Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

        public Task<IReadOnlyList<string>> GetUserPermissionsAsync(int userId) =>
            Task.FromResult<IReadOnlyList<string>>(_permissions.ToList());

        public Task<bool> AuthorizeAsync(int userId, string permissionName) =>
            Task.FromResult(_permissions.Contains(permissionName));

        public Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionNames) =>
            Task.CompletedTask;

        public void InvalidateCache()
        {
        }
    }

    private sealed class ThrowingDashboardService : IDashboardService
    {
        public Task<DashboardSalesSummary> GetSalesSummaryAsync(DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on SalesSummary.");

        public Task<DashboardPurchaseSummary> GetPurchaseSummaryAsync(DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on PurchaseSummary.");

        public Task<DashboardInventorySummary> GetInventorySummaryAsync(bool includeCost, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on InventorySummary.");

        public Task<DashboardFinanceSummary> GetFinanceSummaryAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on FinanceSummary.");

        public Task<IReadOnlyList<DashboardMonthlyTradePoint>> GetSalesVsPurchaseTrendAsync(int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on SalesVsPurchaseTrend.");

        public Task<IReadOnlyList<DashboardTopItemRow>> GetTopSellingItemsAsync(int take = 10, int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on TopSellingItems.");

        public Task<IReadOnlyList<DashboardTopCustomerRow>> GetTopCustomersAsync(int take = 5, int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on TopCustomers.");

        public Task<IReadOnlyList<DashboardCategoryStockRow>> GetStockValueByCategoryAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on StockValueByCategory.");

        public Task<DashboardProductionTrend> GetProductionTrendAsync(int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on ProductionTrend.");

        public Task<IReadOnlyList<LowStockRow>> GetLowStockItemsAsync(int take = 10, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Index must not block on LowStockItems.");
    }

    private sealed class CancelledDashboardService : IDashboardService
    {
        public Task<DashboardSalesSummary> GetSalesSummaryAsync(DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<DashboardSalesSummary>(cancellationToken);

        public Task<DashboardPurchaseSummary> GetPurchaseSummaryAsync(DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<DashboardPurchaseSummary>(cancellationToken);

        public Task<DashboardInventorySummary> GetInventorySummaryAsync(bool includeCost, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<DashboardInventorySummary>(cancellationToken);

        public Task<DashboardFinanceSummary> GetFinanceSummaryAsync(CancellationToken cancellationToken = default) =>
            Task.FromCanceled<DashboardFinanceSummary>(cancellationToken);

        public Task<IReadOnlyList<DashboardMonthlyTradePoint>> GetSalesVsPurchaseTrendAsync(int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<IReadOnlyList<DashboardMonthlyTradePoint>>(cancellationToken);

        public Task<IReadOnlyList<DashboardTopItemRow>> GetTopSellingItemsAsync(int take = 10, int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<IReadOnlyList<DashboardTopItemRow>>(cancellationToken);

        public Task<IReadOnlyList<DashboardTopCustomerRow>> GetTopCustomersAsync(int take = 5, int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<IReadOnlyList<DashboardTopCustomerRow>>(cancellationToken);

        public Task<IReadOnlyList<DashboardCategoryStockRow>> GetStockValueByCategoryAsync(CancellationToken cancellationToken = default) =>
            Task.FromCanceled<IReadOnlyList<DashboardCategoryStockRow>>(cancellationToken);

        public Task<DashboardProductionTrend> GetProductionTrendAsync(int months = 12, DateTime? asOfDate = null, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<DashboardProductionTrend>(cancellationToken);

        public Task<IReadOnlyList<LowStockRow>> GetLowStockItemsAsync(int take = 10, CancellationToken cancellationToken = default) =>
            Task.FromCanceled<IReadOnlyList<LowStockRow>>(cancellationToken);
    }
}
