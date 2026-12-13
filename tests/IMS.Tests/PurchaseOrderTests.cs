using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Purchase;
using IMS.Service.Sales;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// Purchase orders (plan §8.4): numbering, server-side totals, base-unit quantities from the
/// purchase UoM, the approval rule and the status flow.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class PurchaseOrderTests
{
    private readonly StockPostgresFixture _database;

    public PurchaseOrderTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Purchase_order_numbers_lines_and_computes_totals_in_base_units()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var gross = await CreateGrossUomAsync(db, item, 144m);
        var supplier = await CreateSupplierAsync(db);
        var service = CreateService(db);

        var created = await service.CreateAsync(
            supplier.Id,
            new DateTime(2034, 1, 15),
            new DateTime(2034, 2, 1),
            "first order",
            new[] { new PurchaseOrderLineInput(item.Id, gross.Id, 10m, 360m, 18m) });

        Assert.StartsWith("PO-", created.PoNo);

        var details = await service.GetAsync(created.Id);

        Assert.NotNull(details);
        Assert.Equal(PurchaseOrderStatus.Approved, details!.Status);
        Assert.Equal(supplier.Name, details.Supplier);
        Assert.Equal(3600m, details.SubTotal);
        Assert.Equal(648m, details.TaxTotal);
        Assert.Equal(4248m, details.Total);

        var line = Assert.Single(details.Lines);

        Assert.Equal(gross.Name, line.Uom);
        Assert.Equal(10m, line.Qty);
        Assert.Equal(1440m, line.QtyBase);
        Assert.Equal(360m, line.UnitPrice);
        Assert.Equal(1440m, line.PendingQtyBase);
    }

    [Fact]
    public async Task Approval_requires_a_different_user_when_the_setting_is_on()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var supplier = await CreateSupplierAsync(db);
        var service = CreateService(db);
        var settings = new SettingService(db);

        try
        {
            await settings.SetAsync(SettingNames.PurchaseRequireSeparateApprover, "true");

            var created = await service.CreateAsync(
                supplier.Id,
                DateTime.Today,
                null,
                null,
                new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 5m, 100m, 0m) });

            var order = await db.PurchaseOrders.SingleAsync(p => p.Id == created.Id);
            order.Status = PurchaseOrderStatus.Draft;
            order.CreatedByUserId = 7;
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<BusinessException>(() => service.ApproveAsync(created.Id, 7));

            await service.ApproveAsync(created.Id, 8);

            var approved = await service.GetAsync(created.Id);

            Assert.Equal(PurchaseOrderStatus.Approved, approved!.Status);
            Assert.Equal(8, approved.ApprovedByUserId);

            // Turning the rule off lets the creator approve their own order.
            await settings.SetAsync(SettingNames.PurchaseRequireSeparateApprover, "false");

            var second = await service.CreateAsync(
                supplier.Id,
                DateTime.Today,
                null,
                null,
                new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 2m, 100m, 0m) });

            var secondOrder = await db.PurchaseOrders.SingleAsync(p => p.Id == second.Id);
            secondOrder.Status = PurchaseOrderStatus.Draft;
            secondOrder.CreatedByUserId = 7;
            await db.SaveChangesAsync();

            await service.ApproveAsync(second.Id, 7);

            Assert.Equal(PurchaseOrderStatus.Approved, (await service.GetAsync(second.Id))!.Status);
        }
        finally
        {
            await settings.SetAsync(SettingNames.PurchaseRequireSeparateApprover, "false");
        }
    }

    [Fact]
    public async Task Only_drafts_can_be_edited_and_cancelled_orders_follow_the_flow()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var supplier = await CreateSupplierAsync(db);
        var service = CreateService(db);

        var created = await service.CreateAsync(
            supplier.Id,
            DateTime.Today,
            null,
            null,
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 10m, 50m, 0m) });

        // Once created directly as Approved, a PO cannot be edited.
        await Assert.ThrowsAsync<BusinessException>(() => service.UpdateAsync(
            created.Id,
            supplier.Id,
            DateTime.Today,
            null,
            "edited",
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 7m, 50m, 0m) }));

        var poPayment = await db.PurchaseOrderPayments
            .AsNoTracking()
            .SingleAsync(p => p.PoId == created.Id);
        Assert.Equal(SupplierPaymentStatus.Pending, poPayment.Status);
        Assert.Equal(500m, poPayment.TotalAmount);

        await service.CancelAsync(created.Id);

        Assert.Equal(PurchaseOrderStatus.Cancelled, (await service.GetAsync(created.Id))!.Status);
        var cancelledPayment = await db.PurchaseOrderPayments
            .AsNoTracking()
            .SingleAsync(p => p.PoId == created.Id);
        Assert.Equal(SupplierPaymentStatus.Cancelled, cancelledPayment.Status);

        await Assert.ThrowsAsync<BusinessException>(() => service.CancelAsync(created.Id));
    }

    [Fact]
    public async Task Four_line_po_receives_two_lines_partially_then_completes_and_closes()
    {
        using var db = _database.CreateContext();
        var item1 = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var item2 = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var item3 = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var item4 = await StockTestData.CreateItemAsync(db, itemType: ItemType.Packaging);
        var gross = await CreateGrossUomAsync(db, item1, 144m);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var supplier = await CreateSupplierAsync(db);

        var poService = CreateService(db);
        var grnService = CreateReceiptService(db);

        var po = await poService.CreateAsync(
            supplier.Id,
            new DateTime(2034, 3, 1),
            new DateTime(2034, 3, 10),
            "4-row button material order",
            new[]
            {
                new PurchaseOrderLineInput(item1.Id, gross.Id, 10m, 360m, 0m),       // 1440 base
                new PurchaseOrderLineInput(item2.Id, item2.BaseUomId, 50m, 200m, 0m),
                new PurchaseOrderLineInput(item3.Id, item3.BaseUomId, 20m, 100m, 0m),
                new PurchaseOrderLineInput(item4.Id, item4.BaseUomId, 100m, 10m, 0m)
            });

        var beforeReceive = await poService.GetAsync(po.Id);
        Assert.NotNull(beforeReceive);
        Assert.Equal(4, beforeReceive!.Lines.Count);

        var line1Id = beforeReceive.Lines[0].Id;
        var line2Id = beforeReceive.Lines[1].Id;
        var line3Id = beforeReceive.Lines[2].Id;
        var line4Id = beforeReceive.Lines[3].Id;

        // First delivery: receive full qty on rows 1 & 2, leave rows 3 & 4 as 0 (pending).
        var grn1 = await grnService.PostFromPoAsync(
            po.Id,
            warehouse.Id,
            new DateTime(2034, 3, 3),
            "INV-001",
            otherCharges: 0m,
            remarks: "First partial shipment (2 of 4 rows)",
            lines: new[]
            {
                new PoReceiptLineInput(line1Id, 10m),
                new PoReceiptLineInput(line2Id, 50m),
                new PoReceiptLineInput(line3Id, 0m),
                new PoReceiptLineInput(line4Id, 0m)
            });

        Assert.StartsWith("GRN-", grn1.GrnNo);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, grn1.PoStatus);

        var afterFirst = await poService.GetAsync(po.Id);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, afterFirst!.Status);
        Assert.Equal("Received", afterFirst.Lines[0].LineStatus);
        Assert.Equal(0m, afterFirst.Lines[0].PendingQty);
        Assert.Equal("Received", afterFirst.Lines[1].LineStatus);
        Assert.Equal(0m, afterFirst.Lines[1].PendingQty);
        Assert.Equal("Pending", afterFirst.Lines[2].LineStatus);
        Assert.Equal(20m, afterFirst.Lines[2].PendingQty);
        Assert.Equal("Pending", afterFirst.Lines[3].LineStatus);
        Assert.Equal(100m, afterFirst.Lines[3].PendingQty);
        Assert.Single(afterFirst.ReceiptList);

        // Stock balances updated in base UoM (10 Gross = 1440 Pcs, UnitCost = 360 / 144 = 2.5).
        var stockService = new StockService(db, new SettingService(db));
        var bal1 = await stockService.GetBalanceAsync(item1.Id, warehouse.Id);
        var bal2 = await stockService.GetBalanceAsync(item2.Id, warehouse.Id);
        var bal3 = await stockService.GetBalanceAsync(item3.Id, warehouse.Id);

        Assert.Equal(1440m, bal1!.QtyOnHand);
        Assert.Equal(2.5m, bal1.AvgCost);
        Assert.Equal(50m, bal2!.QtyOnHand);
        Assert.Equal(200m, bal2.AvgCost);
        Assert.Null(bal3);

        // Second delivery: partial qty on row 3 (8 of 20), row 4 still 0 -> row 3 becomes Partial.
        await grnService.PostFromPoAsync(
            po.Id,
            warehouse.Id,
            new DateTime(2034, 3, 5),
            "INV-002",
            otherCharges: 0m,
            remarks: "Partial row 3",
            lines: new[] { new PoReceiptLineInput(line3Id, 8m) });

        var afterSecond = await poService.GetAsync(po.Id);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, afterSecond!.Status);
        Assert.Equal("Partial", afterSecond.Lines[2].LineStatus);
        Assert.Equal(12m, afterSecond.Lines[2].PendingQty);
        Assert.Equal("Pending", afterSecond.Lines[3].LineStatus);

        // Third delivery: remaining 12 on row 3 and all 100 on row 4 -> PO becomes Received.
        var grn3 = await grnService.PostFromPoAsync(
            po.Id,
            warehouse.Id,
            new DateTime(2034, 3, 7),
            "INV-003",
            otherCharges: 0m,
            remarks: "Final shipment",
            lines: new[]
            {
                new PoReceiptLineInput(line3Id, 12m),
                new PoReceiptLineInput(line4Id, 100m)
            });

        Assert.Equal(PurchaseOrderStatus.Received, grn3.PoStatus);

        var completed = await poService.GetAsync(po.Id);
        Assert.Equal(PurchaseOrderStatus.Received, completed!.Status);
        Assert.All(completed.Lines, l => Assert.Equal("Received", l.LineStatus));
        Assert.Equal(3, completed.ReceiptList.Count);

        // Closing a received PO locks it against further actions.
        await poService.CloseAsync(po.Id);
        Assert.Equal(PurchaseOrderStatus.Closed, (await poService.GetAsync(po.Id))!.Status);
    }

    [Fact]
    public async Task Tolerance_freight_allocation_last_price_and_grn_cancellation_work_end_to_end()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var supplier = await CreateSupplierAsync(db);

        var poService = CreateService(db);
        var grnService = CreateReceiptService(db);
        var stockService = new StockService(db, new SettingService(db));

        var po = await poService.CreateAsync(
            supplier.Id,
            new DateTime(2034, 4, 1),
            null,
            null,
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 100m, 200m, 0m) });

        var poLineId = Assert.Single((await poService.GetAsync(po.Id))!.Lines).Id;

        // Default tolerance is 5%, so 106 (> 105) is rejected.
        await Assert.ThrowsAsync<BusinessException>(() => grnService.PostFromPoAsync(
            po.Id,
            warehouse.Id,
            new DateTime(2034, 4, 2),
            null,
            otherCharges: 0m,
            remarks: null,
            lines: new[] { new PoReceiptLineInput(poLineId, 106m) }));

        // Receiving 100 @ 200 with 1,000 freight -> landed unit cost = 200 + (1000 / 100) = 210.
        var grn = await grnService.PostFromPoAsync(
            po.Id,
            warehouse.Id,
            new DateTime(2034, 4, 2),
            "BILL-77",
            otherCharges: 1000m,
            remarks: "With freight",
            lines: new[] { new PoReceiptLineInput(poLineId, 100m, 200m) });

        Assert.Equal(PurchaseOrderStatus.Received, grn.PoStatus);

        var balance = await stockService.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(100m, balance!.QtyOnHand);
        Assert.Equal(210m, balance.AvgCost);

        // Supplier last purchase price reflects the posted GRN unit cost (before freight).
        var lastPrices = await poService.GetLastPurchasePricesAsync(supplier.Id);
        Assert.Equal(200m, lastPrices[item.Id]);

        // Cancelling the GRN reverses stock and restores the PO back to Approved.
        await grnService.CancelAsync(grn.Id);

        var balanceAfterCancel = await stockService.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(0m, balanceAfterCancel!.QtyOnHand);

        var poAfterCancel = await poService.GetAsync(po.Id);
        Assert.Equal(PurchaseOrderStatus.Approved, poAfterCancel!.Status);
        Assert.Equal(100m, Assert.Single(poAfterCancel.Lines).PendingQtyBase);
    }

    [Fact]
    public async Task International_po_with_multiple_grn_expenses_computes_pkr_landed_cost_and_international_so_saves_dual_totals()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var supplier = await CreateSupplierAsync(db);

        var poService = CreateService(db);
        var grnService = CreateReceiptService(db);
        var expTypeService = new ExpenseTypeService(db);
        var stockService = new StockService(db, new SettingService(db));

        var customExpType = await expTypeService.CreateAsync($"Wharfage-{StockTestData.Token()}", "Port wharfage");

        // International PO: 1000 kg @ USD 2 = USD 2,000, user enters PKR 560,000
        var po = await poService.CreateAsync(
            supplier.Id,
            new DateTime(2034, 6, 1),
            null,
            "Import from China",
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 1000m, 2m, 0m) },
            CancellationToken.None,
            TradeScope.International,
            "China",
            "USD",
            560000m);

        var poDetails = await poService.GetAsync(po.Id);
        Assert.Equal(TradeScope.International, poDetails!.OrderScope);
        Assert.Equal("China", poDetails.Country);
        Assert.Equal("USD", poDetails.CurrencyCode);
        Assert.Equal(2000m, poDetails.TotalFc);
        Assert.Equal(560000m, poDetails.Total);

        var poLineId = Assert.Single(poDetails.Lines).Id;

        // Receive 1000 kg with PKR 560,000 goods value + 2 expense lines (40,000 + 20,000 = 60,000)
        // Expected LandedUnitCost = (560,000 + 60,000) / 1000 = 620 PKR/kg
        var grn = await grnService.PostFromPoAsync(
            po.Id,
            warehouse.Id,
            new DateTime(2034, 6, 10),
            "GD-8891",
            otherCharges: 0m,
            remarks: "Port clearance",
            lines: new[] { new PoReceiptLineInput(poLineId, 1000m, 2m) },
            CancellationToken.None,
            goodsTotalPkr: 560000m,
            expenses: new[]
            {
                new GrnExpenseInput(customExpType.Id, 40000m, "Karachi Port", "WP-101"),
                new GrnExpenseInput(customExpType.Id, 20000m, "Clearing Agent", "CL-202")
            });

        var grnDetails = await grnService.GetAsync(grn.Id);
        Assert.Equal(TradeScope.International, grnDetails!.OrderScope);
        Assert.Equal("USD", grnDetails.CurrencyCode);
        Assert.Equal(2000m, grnDetails.TotalFc);
        Assert.Equal(60000m, grnDetails.OtherCharges);
        Assert.Equal(620000m, grnDetails.Total);
        Assert.Equal(2, grnDetails.ExpenseList.Count);

        var poAfterGrn = await poService.GetAsync(po.Id);
        Assert.NotNull(poAfterGrn);
        var poReceiptSummary = Assert.Single(poAfterGrn!.ReceiptList);
        Assert.Equal(60000m, poReceiptSummary.OtherCharges);
        Assert.Equal(2, poAfterGrn.ExpenseList.Count);
        Assert.Equal(60000m, poAfterGrn.ExpenseList.Sum(e => e.Amount));

        var bal = await stockService.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(1000m, bal!.QtyOnHand);
        Assert.Equal(620m, bal.AvgCost);

        // International SO: dual FC + PKR totals
        var customer = new Customer
        {
            Code = $"CUST-{StockTestData.Token()}",
            Name = $"Export Buyer {StockTestData.Token()}",
            Country = "United States",
            CurrencyCode = "USD"
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();

        var finishedItem = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var soService = new SalesOrderService(db, new DocumentSequenceService(db));
        var so = await soService.CreateAsync(
            customer.Id,
            new DateTime(2034, 6, 15),
            null,
            "Export order",
            new[] { new SalesOrderLineInput(finishedItem.Id, finishedItem.BaseUomId, 100m, 5m, 0m, 0m) },
            CancellationToken.None,
            TradeScope.International,
            "United States",
            "USD",
            140000m);

        var soDetails = await soService.GetAsync(so.Id);
        Assert.Equal(TradeScope.International, soDetails!.OrderScope);
        Assert.Equal("United States", soDetails.Country);
        Assert.Equal("USD", soDetails.CurrencyCode);
        Assert.Equal(500m, soDetails.TotalFc);
        Assert.Equal(140000m, soDetails.Total);
    }

    [Fact]
    public async Task International_po_calculates_both_foreign_and_pkr_totals_from_line_prices()
    {
        using var db = _database.CreateContext();
        var item1 = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var item2 = await StockTestData.CreateItemAsync(db, itemType: ItemType.Packaging);
        var supplier = await CreateSupplierAsync(db);
        var poService = CreateService(db);

        // Line 1: 100 @ USD 2 / PKR 560 (10% tax) -> FC 200 + 20 = 220, PKR 56,000 + 5,600 = 61,600
        // Line 2: 50  @ USD 4 / PKR 1120 (0% tax) -> FC 200, PKR 56,000
        var po = await poService.CreateAsync(
            supplier.Id,
            new DateTime(2034, 7, 1),
            null,
            "Line-level dual currency",
            new[]
            {
                new PurchaseOrderLineInput(item1.Id, item1.BaseUomId, 100m, 2m, 10m, UnitPricePkr: 560m),
                new PurchaseOrderLineInput(item2.Id, item2.BaseUomId, 50m, 4m, 0m, UnitPricePkr: 1120m)
            },
            CancellationToken.None,
            TradeScope.International,
            "China",
            "USD");

        var details = await poService.GetAsync(po.Id);
        Assert.NotNull(details);
        Assert.Equal(400m, details!.SubTotalFc);
        Assert.Equal(20m, details.TaxTotalFc);
        Assert.Equal(420m, details.TotalFc);

        Assert.Equal(112000m, details.SubTotal);
        Assert.Equal(5600m, details.TaxTotal);
        Assert.Equal(117600m, details.Total);

        Assert.Equal(2m, details.Lines[0].UnitPriceFc);
        Assert.Equal(560m, details.Lines[0].UnitPrice);
        Assert.Equal(200m, details.Lines[0].LineTotalFc);
        Assert.Equal(56000m, details.Lines[0].LineTotal);
    }

    [Fact]
    public async Task Receiving_one_line_through_the_row_action_updates_only_that_line_and_stock()
    {
        using var db = _database.CreateContext();
        var item1 = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var item2 = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var supplier = await CreateSupplierAsync(db);

        var poService = CreateService(db);
        var grnService = CreateReceiptService(db);
        var stockService = new StockService(db, new SettingService(db));

        var po = await poService.CreateAsync(
            supplier.Id,
            DateTime.Today,
            null,
            null,
            new[]
            {
                new PurchaseOrderLineInput(item1.Id, item1.BaseUomId, 10m, 25m, 0m),
                new PurchaseOrderLineInput(item2.Id, item2.BaseUomId, 4m, 50m, 0m)
            });

        var lines = (await poService.GetAsync(po.Id))!.Lines;

        var first = await grnService.ReceivePendingLineAsync(po.Id, lines[0].Id, warehouse.Id);

        Assert.StartsWith("GRN-", first.GrnNo);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, first.PoStatus);

        var afterFirst = await poService.GetAsync(po.Id);

        Assert.Equal("Received", afterFirst!.Lines[0].LineStatus);
        Assert.Equal("Pending", afterFirst.Lines[1].LineStatus);
        Assert.Equal(4m, afterFirst.Lines[1].PendingQty);

        var balance1 = await stockService.GetBalanceAsync(item1.Id, warehouse.Id);
        Assert.Equal(10m, balance1!.QtyOnHand);
        Assert.Null(await stockService.GetBalanceAsync(item2.Id, warehouse.Id));

        // A fully received line cannot be booked again through the row action.
        await Assert.ThrowsAsync<BusinessException>(() =>
            grnService.ReceivePendingLineAsync(po.Id, lines[0].Id, warehouse.Id));

        // Receiving the remaining line completes the whole order.
        var second = await grnService.ReceivePendingLineAsync(po.Id, lines[1].Id, warehouse.Id);

        Assert.Equal(PurchaseOrderStatus.Received, second.PoStatus);
        Assert.Equal(PurchaseOrderStatus.Received, (await poService.GetAsync(po.Id))!.Status);
    }

    private static PurchaseOrderService CreateService(AppDbContext dbContext) =>
        new(dbContext, new DocumentSequenceService(dbContext), new SettingService(dbContext));

    private static GoodsReceiptService CreateReceiptService(AppDbContext dbContext)
    {
        var settings = new SettingService(dbContext);
        return new GoodsReceiptService(
            dbContext,
            new StockService(dbContext, settings),
            new DocumentSequenceService(dbContext),
            settings);
    }

    private static async Task<Supplier> CreateSupplierAsync(AppDbContext dbContext)
    {
        var supplier = new Supplier
        {
            Code = $"SUP-{StockTestData.Token()}",
            Name = $"Test supplier {StockTestData.Token()}"
        };

        dbContext.Suppliers.Add(supplier);
        await dbContext.SaveChangesAsync();

        return supplier;
    }

    private static async Task<UnitOfMeasure> CreateGrossUomAsync(
        AppDbContext dbContext,
        Item item,
        decimal factorToBase)
    {
        var uom = new UnitOfMeasure { Name = $"Gross-{StockTestData.Token()}" };

        dbContext.UnitsOfMeasure.Add(uom);
        await dbContext.SaveChangesAsync();

        dbContext.ItemUoms.Add(new ItemUom
        {
            ItemId = item.Id,
            UomId = uom.Id,
            FactorToBase = factorToBase
        });

        await dbContext.SaveChangesAsync();

        return uom;
    }
}
