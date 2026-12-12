using IMS.Core.Domain.Masters;
using IMS.Core.Domain.Purchase;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Purchase;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// Supplier payments (plan §8.4): full allocation over posted goods receipts, outstanding checks,
/// cancellation reversal and the supplier ledger.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class SupplierPaymentTests
{
    private readonly StockPostgresFixture _database;

    public SupplierPaymentTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Payment_is_fully_allocated_and_updates_receipt_paid_amounts_and_ledger()
    {
        using var db = _database.CreateContext();
        var supplier = await CreateSupplierAsync(db, openingBalance: 50m);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);

        var receipts = await CreatePostedReceiptsAsync(db, supplier, warehouse, item);

        Assert.Equal(400m, receipts[0].Total);
        Assert.Equal(600m, receipts[1].Total);

        var paymentService = CreatePaymentService(db);
        var outstanding = await paymentService.GetOutstandingGrnsAsync(supplier.Id);

        Assert.Equal(2, outstanding.Count);
        Assert.Equal(400m, outstanding[0].Outstanding);
        Assert.Equal(600m, outstanding[1].Outstanding);

        var payment = await paymentService.CreateAsync(
            supplier.Id,
            new DateTime(2035, 3, 10),
            500m,
            PaymentMethod.BankTransfer,
            "TX-9001",
            "part payment",
            new[]
            {
                new SupplierPaymentAllocationInput(receipts[0].Id, 350m),
                new SupplierPaymentAllocationInput(receipts[1].Id, 150m)
            });

        Assert.StartsWith("PAY-", payment.PayNo);
        Assert.Equal(500m, payment.Amount);

        var afterPayment = await paymentService.GetOutstandingGrnsAsync(supplier.Id);

        Assert.Equal(50m, Assert.Single(afterPayment, g => g.GrnId == receipts[0].Id).Outstanding);
        Assert.Equal(450m, Assert.Single(afterPayment, g => g.GrnId == receipts[1].Id).Outstanding);

        var details = await paymentService.GetAsync(payment.Id);

        Assert.NotNull(details);
        Assert.False(details!.IsCancelled);
        Assert.Equal(2, details.Allocations.Count);
        Assert.Equal(500m, details.Allocations.Sum(a => a.Amount));

        var ledger = await paymentService.GetLedgerAsync(new SupplierLedgerQuery
        {
            SupplierId = supplier.Id
        });

        Assert.Equal(50m, ledger.OpeningBalance);
        Assert.Equal(1000m, ledger.TotalCredit);
        Assert.Equal(500m, ledger.TotalDebit);
        Assert.Equal(550m, ledger.ClosingBalance);
    }

    [Fact]
    public async Task Payment_must_be_fully_allocated_and_cannot_exceed_outstanding()
    {
        using var db = _database.CreateContext();
        var supplier = await CreateSupplierAsync(db, openingBalance: 0m);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);

        var receipts = await CreatePostedReceiptsAsync(db, supplier, warehouse, item);
        var paymentService = CreatePaymentService(db);

        await Assert.ThrowsAsync<BusinessException>(() => paymentService.CreateAsync(
            supplier.Id,
            DateTime.Today,
            100m,
            PaymentMethod.Cash,
            null,
            null,
            new[] { new SupplierPaymentAllocationInput(receipts[0].Id, 90m) }));

        await Assert.ThrowsAsync<BusinessException>(() => paymentService.CreateAsync(
            supplier.Id,
            DateTime.Today,
            500m,
            PaymentMethod.Cash,
            null,
            null,
            new[] { new SupplierPaymentAllocationInput(receipts[0].Id, 500m) }));

        var saved = await paymentService.CreateAsync(
            supplier.Id,
            DateTime.Today,
            400m,
            PaymentMethod.Cash,
            null,
            null,
            new[] { new SupplierPaymentAllocationInput(receipts[0].Id, 400m) });

        Assert.Equal(400m, saved.Amount);
        Assert.DoesNotContain(
            await paymentService.GetOutstandingGrnsAsync(supplier.Id),
            g => g.GrnId == receipts[0].Id);
    }

    [Fact]
    public async Task Cancelling_payment_reverses_allocations_and_restores_the_ledger()
    {
        using var db = _database.CreateContext();
        var supplier = await CreateSupplierAsync(db, openingBalance: 50m);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);

        var receipts = await CreatePostedReceiptsAsync(db, supplier, warehouse, item);
        var paymentService = CreatePaymentService(db);

        var payment = await paymentService.CreateAsync(
            supplier.Id,
            DateTime.Today,
            400m,
            PaymentMethod.Cash,
            null,
            null,
            new[] { new SupplierPaymentAllocationInput(receipts[0].Id, 400m) });

        await paymentService.CancelAsync(payment.Id);

        var details = await paymentService.GetAsync(payment.Id);

        Assert.NotNull(details);
        Assert.True(details!.IsCancelled);
        Assert.NotNull(details.CancelledAtUtc);

        var receipt = await db.GoodsReceipts
            .AsNoTracking()
            .SingleAsync(g => g.Id == receipts[0].Id);
        Assert.Equal(0m, receipt.PaidAmount);

        var ledger = await paymentService.GetLedgerAsync(new SupplierLedgerQuery
        {
            SupplierId = supplier.Id
        });

        Assert.Equal(50m, ledger.OpeningBalance);
        Assert.Equal(1000m, ledger.TotalCredit);
        Assert.Equal(0m, ledger.TotalDebit);
        Assert.Equal(1050m, ledger.ClosingBalance);

        await Assert.ThrowsAsync<BusinessException>(() => paymentService.CancelAsync(payment.Id));
    }

    [Fact]
    public async Task Purchase_order_creates_pending_parent_payment_with_partial_installments_and_supplier_expenses()
    {
        using var db = _database.CreateContext();
        var supplier = await CreateSupplierAsync(db, openingBalance: 0m);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var expType = new ExpenseType { Name = $"Freight-{StockTestData.Token()}", IsActive = true };
        db.ExpenseTypes.Add(expType);
        await db.SaveChangesAsync();

        var settings = new SettingService(db);
        var seq = new DocumentSequenceService(db);
        var orderService = new PurchaseOrderService(db, seq, settings);
        var receiptService = new GoodsReceiptService(db, new StockService(db, settings), seq, settings);
        var paymentService = new SupplierPaymentService(db, seq);

        // 1. Creating PO automatically creates 1 Pending Parent Payment (1,000 PKR)
        var order = await orderService.CreateAsync(
            supplier.Id,
            new DateTime(2035, 5, 1),
            null,
            null,
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 10m, 100m, 0m) });

        var poPayment = await paymentService.GetOrderPaymentByPoIdAsync(order.Id);
        Assert.NotNull(poPayment);
        Assert.Equal(SupplierPaymentStatus.Pending, poPayment!.Status);
        Assert.Equal(1000m, poPayment.TotalAmount);
        Assert.Equal(0m, poPayment.PaidAmount);
        Assert.Equal(1000m, poPayment.RemainingAmount);

        // Unpaid PO should NOT create fake payable in Supplier Ledger before GRN or Payment
        var ledgerBefore = await paymentService.GetLedgerAsync(new SupplierLedgerQuery { SupplierId = supplier.Id });
        Assert.Equal(0m, ledgerBefore.ClosingBalance);

        // 2. Add partial installment (400 PKR) -> PartiallyPaid, child history has 1 installment
        var p1 = await paymentService.AddInstallmentAsync(
            poPayment.Id,
            new DateTime(2035, 5, 2),
            400m,
            PaymentMethod.Cash,
            null,
            "Advance 1");

        var afterP1 = await paymentService.GetOrderPaymentAsync(poPayment.Id);
        Assert.Equal(SupplierPaymentStatus.PartiallyPaid, afterP1!.Status);
        Assert.Equal(400m, afterP1.PaidAmount);
        Assert.Equal(600m, afterP1.RemainingAmount);
        Assert.Single(afterP1.Installments);

        // PO cannot be cancelled while PaidAmount > 0
        await Assert.ThrowsAsync<BusinessException>(() => orderService.CancelAsync(order.Id));

        // 3. Receive PO with 2 extra expenses: 150 AddToSupplierPayment=true, 200 AddToSupplierPayment=false
        var poLineId = Assert.Single((await orderService.GetAsync(order.Id))!.Lines).Id;
        await receiptService.PostFromPoAsync(
            order.Id,
            warehouse.Id,
            new DateTime(2035, 5, 3),
            "SUP-INV-1",
            0m,
            null,
            new[] { new PoReceiptLineInput(poLineId, 10m) },
            expenses: new[]
            {
                new GrnExpenseInput(expType.Id, 150m, supplier.Name, "B-1", "Supplier freight", AddToSupplierPayment: true),
                new GrnExpenseInput(expType.Id, 200m, "Clearing Agent", "B-2", "3rd party", AddToSupplierPayment: false)
            });

        var afterGrn = await paymentService.GetOrderPaymentAsync(poPayment.Id);
        Assert.Equal(1000m, afterGrn!.OrderAmount);
        Assert.Equal(150m, afterGrn.SupplierExpenseAmount);
        Assert.Equal(1150m, afterGrn.TotalAmount);
        Assert.Equal(750m, afterGrn.RemainingAmount);

        // Supplier Ledger should count GRN goods (1000) + supplier-side expense (150) = 1150 Credit, minus 400 Debit = 750 Closing
        var ledgerAfterGrn = await paymentService.GetLedgerAsync(new SupplierLedgerQuery { SupplierId = supplier.Id });
        Assert.Equal(1150m, ledgerAfterGrn.TotalCredit);
        Assert.Equal(400m, ledgerAfterGrn.TotalDebit);
        Assert.Equal(750m, ledgerAfterGrn.ClosingBalance);

        // 4. Pay remaining 750 -> Paid
        await paymentService.AddInstallmentAsync(
            poPayment.Id,
            new DateTime(2035, 5, 4),
            750m,
            PaymentMethod.BankTransfer,
            "TX-750",
            "Final");

        var afterPaid = await paymentService.GetOrderPaymentAsync(poPayment.Id);
        Assert.Equal(SupplierPaymentStatus.Paid, afterPaid!.Status);
        Assert.Equal(1150m, afterPaid.PaidAmount);
        Assert.Equal(0m, afterPaid.RemainingAmount);
        Assert.Equal(2, afterPaid.Installments.Count);

        // 5. Cancel first installment (400) -> back to PartiallyPaid with 400 remaining
        await paymentService.CancelAsync(p1.Id);
        var afterCancel = await paymentService.GetOrderPaymentAsync(poPayment.Id);
        Assert.Equal(SupplierPaymentStatus.PartiallyPaid, afterCancel!.Status);
        Assert.Equal(750m, afterCancel.PaidAmount);
        Assert.Equal(400m, afterCancel.RemainingAmount);
    }

    private static async Task<List<GoodsReceipt>> CreatePostedReceiptsAsync(
        AppDbContext db,
        Supplier supplier,
        Warehouse warehouse,
        Item item)
    {
        var orderService = new PurchaseOrderService(
            db,
            new DocumentSequenceService(db),
            new SettingService(db));

        var settings = new SettingService(db);
        var receiptService = new GoodsReceiptService(
            db,
            new StockService(db, settings),
            new DocumentSequenceService(db),
            settings);

        var order = await orderService.CreateAsync(
            supplier.Id,
            new DateTime(2035, 3, 1),
            null,
            null,
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 10m, 100m, 0m) });

        var line = (await orderService.GetAsync(order.Id))!.Lines.Single();

        var first = await receiptService.PostFromPoAsync(
            order.Id,
            warehouse.Id,
            new DateTime(2035, 3, 2),
            null,
            0m,
            null,
            new[] { new PoReceiptLineInput(line.Id, 4m) });

        var second = await receiptService.PostFromPoAsync(
            order.Id,
            warehouse.Id,
            new DateTime(2035, 3, 3),
            null,
            0m,
            null,
            new[] { new PoReceiptLineInput(line.Id, 6m) });

        return await db.GoodsReceipts
            .Where(g => g.Id == first.Id || g.Id == second.Id)
            .OrderBy(g => g.ReceiptDate)
            .ThenBy(g => g.Id)
            .ToListAsync();
    }

    private static SupplierPaymentService CreatePaymentService(AppDbContext dbContext) =>
        new(dbContext, new DocumentSequenceService(dbContext));

    private static async Task<Supplier> CreateSupplierAsync(AppDbContext dbContext, decimal openingBalance)
    {
        var supplier = new Supplier
        {
            Code = $"SUP-{StockTestData.Token()}",
            Name = $"Test supplier {StockTestData.Token()}",
            OpeningBalance = openingBalance
        };

        dbContext.Suppliers.Add(supplier);
        await dbContext.SaveChangesAsync();

        return supplier;
    }
}
