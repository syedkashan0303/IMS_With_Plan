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

        await orderService.ApproveAsync(order.Id, 42);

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
