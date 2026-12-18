using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Sales;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// Customer payment installments under parent invoices: partial payments with notes and
/// optional next payment due dates, full settlement, cancellation reversal, and validation.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class CustomerPaymentTests
{
    private readonly StockPostgresFixture _database;

    public CustomerPaymentTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Partial_payments_with_note_and_next_due_date_link_under_parent_invoice()
    {
        using var db = _database.CreateContext();
        var (invoiceId, soId, customerId) = await CreatePostedInvoiceAsync(db, qty: 1000m, unitPrice: 1000m);

        var invoiceService = new InvoiceService(db, new DocumentSequenceService(db));
        var paymentService = new CustomerPaymentService(db, new DocumentSequenceService(db));

        var initial = await invoiceService.GetAsync(invoiceId);
        Assert.NotNull(initial);
        Assert.Equal(1_000_000m, initial!.Total);
        Assert.Equal(0m, initial.PaidAmount);
        Assert.Equal(InvoiceStatus.Unpaid, initial.Status);
        Assert.Empty(initial.Payments);

        // Next payment date before payment date is rejected.
        await Assert.ThrowsAsync<BusinessException>(() => paymentService.CreateAsync(
            customerId,
            new DateTime(2034, 7, 10),
            500_000m,
            PaymentMethod.BankTransfer,
            "TXN-BAD",
            "Invalid follow-up date",
            new[] { new CustomerPaymentAllocationInput(invoiceId, 500_000m) },
            nextPaymentDate: new DateTime(2034, 7, 5)));

        // First partial installment: 500,000 paid, remaining 500,000 promised in 1 week.
        var nextDue = new DateTime(2034, 7, 17);
        var first = await paymentService.CreateAsync(
            customerId,
            new DateTime(2034, 7, 10),
            500_000m,
            PaymentMethod.BankTransfer,
            "TXN-001",
            "500k received, remaining 500k promised in 1 week",
            new[] { new CustomerPaymentAllocationInput(invoiceId, 500_000m) },
            nextPaymentDate: nextDue);

        var afterFirst = await invoiceService.GetAsync(invoiceId);
        Assert.NotNull(afterFirst);
        Assert.Equal(InvoiceStatus.Partial, afterFirst!.Status);
        Assert.Equal(500_000m, afterFirst.PaidAmount);
        Assert.Equal(500_000m, afterFirst.Outstanding);
        Assert.Equal(1, afterFirst.ActivePaymentCount);
        Assert.Equal(nextDue, afterFirst.NextPaymentDate);

        var firstRow = Assert.Single(afterFirst.Payments);
        Assert.Equal(first.PayNo, firstRow.PayNo);
        Assert.Equal(500_000m, firstRow.Amount);
        Assert.Equal("500k received, remaining 500k promised in 1 week", firstRow.Remarks);
        Assert.Equal(nextDue, firstRow.NextPaymentDate);
        Assert.False(firstRow.IsCancelled);

        // Overpaying the remaining 500,000 is rejected.
        await Assert.ThrowsAsync<BusinessException>(() => paymentService.CreateAsync(
            customerId,
            new DateTime(2034, 7, 17),
            600_000m,
            PaymentMethod.Cash,
            null,
            "Too much",
            new[] { new CustomerPaymentAllocationInput(invoiceId, 600_000m) }));

        // Second installment settles the invoice in full and marks the SO Paid.
        var second = await paymentService.CreateAsync(
            customerId,
            new DateTime(2034, 7, 17),
            500_000m,
            PaymentMethod.Cheque,
            "CHQ-778",
            "Final settlement",
            new[] { new CustomerPaymentAllocationInput(invoiceId, 500_000m) });

        var afterSecond = await invoiceService.GetAsync(invoiceId);
        Assert.Equal(InvoiceStatus.Paid, afterSecond!.Status);
        Assert.Equal(1_000_000m, afterSecond.PaidAmount);
        Assert.Equal(0m, afterSecond.Outstanding);
        Assert.Equal(2, afterSecond.ActivePaymentCount);
        Assert.Null(afterSecond.NextPaymentDate);

        var soAfterPaid = await db.SalesOrders.AsNoTracking().SingleAsync(s => s.Id == soId);
        Assert.Equal(SalesOrderStatus.Paid, soAfterPaid.Status);

        // Verify payment details exposes NextPaymentDate.
        var firstDetails = await paymentService.GetAsync(first.Id);
        Assert.NotNull(firstDetails);
        Assert.Equal(nextDue, firstDetails!.NextPaymentDate);

        // Cancelling the second installment restores Partial status, remaining balance, and SO status.
        await paymentService.CancelAsync(second.Id);

        var afterCancel = await invoiceService.GetAsync(invoiceId);
        Assert.Equal(InvoiceStatus.Partial, afterCancel!.Status);
        Assert.Equal(500_000m, afterCancel.PaidAmount);
        Assert.Equal(500_000m, afterCancel.Outstanding);
        Assert.Equal(1, afterCancel.ActivePaymentCount);
        Assert.Equal(2, afterCancel.Payments.Count);
        Assert.Equal(nextDue, afterCancel.NextPaymentDate);
        Assert.True(afterCancel.Payments.Single(p => p.PaymentId == second.Id).IsCancelled);

        var soAfterCancel = await db.SalesOrders.AsNoTracking().SingleAsync(s => s.Id == soId);
        Assert.Equal(SalesOrderStatus.Invoiced, soAfterCancel.Status);
    }

    private static async Task<(int InvoiceId, int SoId, int CustomerId)> CreatePostedInvoiceAsync(
        AppDbContext db,
        decimal qty,
        decimal unitPrice)
    {
        var token = StockTestData.Token();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var customer = new Customer
        {
            Code = $"CUST-{token}",
            Name = $"Customer {token}",
            CreditLimit = 0m,
            PaymentTermsDays = 30,
            Country = "Pakistan",
            CurrencyCode = "PKR",
            IsActive = true
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();

        var stockService = new StockService(db, new SettingService(db));
        await stockService.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.OpeningStock,
            QtyBase = qty,
            UnitCost = 100m,
            Date = new DateTime(2034, 7, 1),
            ReferenceType = "OPEN",
            ReferenceNo = $"OPEN-{token}"
        });

        var soService = new SalesOrderService(db, new DocumentSequenceService(db));
        var deliveryService = new DeliveryService(db, stockService, new DocumentSequenceService(db));
        var invoiceService = new InvoiceService(db, new DocumentSequenceService(db));

        var so = await soService.CreateAsync(
            customer.Id,
            new DateTime(2034, 7, 2),
            null,
            null,
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, qty, unitPrice, 0m, 0m) });

        var soDetails = await soService.GetAsync(so.Id);
        var delivery = await deliveryService.PostFromSoAsync(
            so.Id,
            warehouse.Id,
            new DateTime(2034, 7, 3),
            null,
            null,
            new[] { new DeliveryLineInput(soDetails!.Lines[0].Id, qty) });

        var invoice = await invoiceService.CreateFromDeliveryAsync(
            delivery.Id,
            new DateTime(2034, 7, 3),
            null);

        return (invoice.Id, so.Id, customer.Id);
    }
}
