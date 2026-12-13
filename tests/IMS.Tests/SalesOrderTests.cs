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
/// Sales orders (plan §8.5): immediate confirmation, credit limit checks, base-unit conversion,
/// per-line dual currency, edit/cancel rules with deliveries, and case-insensitive search.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class SalesOrderTests
{
    private readonly StockPostgresFixture _database;

    public SalesOrderTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Sales_order_creates_as_confirmed_and_checks_credit_limit()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var gross = await CreateGrossUomAsync(db, item, 144m);
        var customer = await CreateCustomerAsync(db, creditLimit: 5000m);
        var service = CreateService(db);

        // 10 * 400 = 4000, 10% disc -> 3600, 18% tax -> 648, total = 4248 (within 5000 limit).
        var created = await service.CreateAsync(
            customer.Id,
            new DateTime(2034, 4, 10),
            new DateTime(2034, 4, 20),
            "Confirmed on create",
            new[] { new SalesOrderLineInput(item.Id, gross.Id, 10m, 400m, 10m, 18m) },
            confirmerUserId: 1);

        Assert.StartsWith("SO-", created.SoNo);

        var details = await service.GetAsync(created.Id);
        Assert.NotNull(details);
        Assert.Equal(SalesOrderStatus.Confirmed, details!.Status);
        Assert.Equal(1, details.ConfirmedByUserId);
        Assert.NotNull(details.ConfirmedAtUtc);
        Assert.Equal(3600m, details.SubTotal);
        Assert.Equal(648m, details.TaxTotal);
        Assert.Equal(4248m, details.Total);

        var line = Assert.Single(details.Lines);
        Assert.Equal(1440m, line.QtyBase);
        Assert.Equal(1440m, line.PendingQtyBase);
        Assert.Equal("Pending", line.LineStatus);

        // Over credit limit (limit 5000, order 6000) is rejected on create.
        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(
            customer.Id,
            new DateTime(2034, 4, 11),
            null,
            null,
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, 10m, 600m, 0m, 0m) }));
    }

    [Fact]
    public async Task Undelivered_confirmed_so_can_be_edited_but_delivery_locks_edit_and_cancel()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var customer = await CreateCustomerAsync(db);

        var stockService = new StockService(db, new SettingService(db));
        await stockService.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 50m,
            UnitCost = 40m,
            Date = new DateTime(2034, 4, 1),
            ReferenceType = "OPEN",
            ReferenceNo = $"OPEN-{StockTestData.Token()}"
        });

        var soService = CreateService(db);
        var deliveryService = CreateDeliveryService(db);
        var invoiceService = CreateInvoiceService(db);

        var created = await soService.CreateAsync(
            customer.Id,
            new DateTime(2034, 4, 5),
            null,
            "initial",
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, 10m, 100m, 0m, 0m) });

        // Confirmed with no deliveries can be edited.
        await soService.UpdateAsync(
            created.Id,
            customer.Id,
            new DateTime(2034, 4, 5),
            new DateTime(2034, 4, 12),
            "updated before delivery",
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, 12m, 100m, 0m, 0m) });

        var updated = await soService.GetAsync(created.Id);
        Assert.Equal(1200m, updated!.Total);
        Assert.Equal("updated before delivery", updated.Remarks);

        // Partial delivery (5 of 12) locks edit and cancel, and appears on GetAsync.
        var soLineId = updated.Lines[0].Id;
        var del = await deliveryService.PostFromSoAsync(
            created.Id,
            warehouse.Id,
            new DateTime(2034, 4, 6),
            "TRK-99",
            null,
            new[] { new DeliveryLineInput(soLineId, 5m) });

        Assert.Equal(SalesOrderStatus.PartiallyDelivered, del.SoStatus);

        var inv = await invoiceService.CreateFromDeliveryAsync(del.Id, new DateTime(2034, 4, 6), null);

        await Assert.ThrowsAsync<BusinessException>(() => soService.UpdateAsync(
            created.Id,
            customer.Id,
            new DateTime(2034, 4, 5),
            null,
            "blocked",
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, 12m, 100m, 0m, 0m) }));

        await Assert.ThrowsAsync<BusinessException>(() => soService.CancelAsync(created.Id));

        var afterDelivery = await soService.GetAsync(created.Id);
        Assert.Single(afterDelivery!.DeliveryList);
        Assert.Equal(del.DeliveryNo, afterDelivery.DeliveryList[0].DeliveryNo);
        Assert.Single(afterDelivery.InvoiceList);
        Assert.Equal(inv.InvoiceNo, afterDelivery.InvoiceList[0].InvoiceNo);
        Assert.Equal("Partial", afterDelivery.Lines[0].LineStatus);
        Assert.Equal(7m, afterDelivery.Lines[0].PendingQty);
    }

    [Fact]
    public async Task International_so_stores_per_line_pkr_and_fc_and_propagates_to_delivery_and_invoice()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var customer = await CreateCustomerAsync(db, country: "United Arab Emirates", currency: "AED");

        var stockService = new StockService(db, new SettingService(db));
        await stockService.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 20m,
            UnitCost = 100m,
            Date = new DateTime(2034, 5, 1),
            ReferenceType = "OPEN",
            ReferenceNo = $"OPEN-{StockTestData.Token()}"
        });

        var soService = CreateService(db);
        var deliveryService = CreateDeliveryService(db);
        var invoiceService = CreateInvoiceService(db);

        // 4 qty * 10 AED (0% disc, 5% tax) = 40 AED + 2 AED = 42 AED; PKR rate 75 -> 750 PKR/unit = 3000 + 150 = 3150 PKR.
        var created = await soService.CreateAsync(
            customer.Id,
            new DateTime(2034, 5, 2),
            null,
            "Export order",
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, 4m, 10m, 0m, 5m, UnitPricePkr: 750m) },
            orderScope: TradeScope.International,
            country: "United Arab Emirates",
            currencyCode: "AED");

        var details = await soService.GetAsync(created.Id);
        Assert.NotNull(details);
        Assert.Equal("AED", details!.CurrencyCode);
        Assert.Equal(40m, details.SubTotalFc);
        Assert.Equal(2m, details.TaxTotalFc);
        Assert.Equal(42m, details.TotalFc);
        Assert.Equal(3000m, details.SubTotal);
        Assert.Equal(150m, details.TaxTotal);
        Assert.Equal(3150m, details.Total);

        var line = Assert.Single(details.Lines);
        Assert.Equal(10m, line.UnitPriceFc);
        Assert.Equal(40m, line.LineTotalFc);
        Assert.Equal(750m, line.UnitPrice);
        Assert.Equal(3000m, line.LineTotal);

        var delivery = await deliveryService.PostFromSoAsync(
            created.Id,
            warehouse.Id,
            new DateTime(2034, 5, 3),
            null,
            null,
            new[] { new DeliveryLineInput(line.Id, 2m) });

        var delDetails = await deliveryService.GetAsync(delivery.Id);
        Assert.Equal(1500m, delDetails!.SubTotal);
        Assert.Equal(75m, delDetails.TaxTotal);
        Assert.Equal(1575m, delDetails.Total);

        var inv = await invoiceService.CreateFromDeliveryAsync(delivery.Id, new DateTime(2034, 5, 3), null);
        var invDetails = await invoiceService.GetAsync(inv.Id);
        Assert.Equal(1575m, invDetails!.Total);

        var invEntity = await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == inv.Id);
        Assert.Equal(21m, invEntity.TotalFc);
    }

    [Fact]
    public async Task Search_matches_so_customer_and_remarks_case_insensitively()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var customer = await CreateCustomerAsync(db);
        var token = StockTestData.Token().ToUpperInvariant();
        var service = CreateService(db);

        var created = await service.CreateAsync(
            customer.Id,
            new DateTime(2034, 6, 1),
            null,
            $"Urgent Export {token}",
            new[] { new SalesOrderLineInput(item.Id, item.BaseUomId, 1m, 100m, 0m, 0m) });

        var page = await service.SearchAsync(new SalesOrderSearchQuery
        {
            Search = $"urgent export {token.ToLowerInvariant()}",
            PageIndex = 1,
            PageSize = 10
        });

        Assert.Contains(page, r => r.Id == created.Id);
    }

    [Fact]
    public async Task Raw_materials_are_excluded_from_so_item_options_and_rejected_on_so_create()
    {
        using var db = _database.CreateContext();
        var finished = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var raw = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var packaging = await StockTestData.CreateItemAsync(db, itemType: ItemType.Packaging);
        var customer = await CreateCustomerAsync(db);
        var service = CreateService(db);

        var options = await service.GetItemOptionsAsync();
        Assert.Contains(options, o => o.Id == finished.Id);
        Assert.DoesNotContain(options, o => o.Id == raw.Id);
        Assert.DoesNotContain(options, o => o.Id == packaging.Id);

        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(
            customer.Id,
            new DateTime(2034, 6, 2),
            null,
            null,
            new[] { new SalesOrderLineInput(raw.Id, raw.BaseUomId, 2m, 50m, 0m, 0m) }));
    }

    private static SalesOrderService CreateService(AppDbContext db) =>
        new(db, new DocumentSequenceService(db));

    private static DeliveryService CreateDeliveryService(AppDbContext db) =>
        new(db, new StockService(db, new SettingService(db)), new DocumentSequenceService(db));

    private static InvoiceService CreateInvoiceService(AppDbContext db) =>
        new(db, new DocumentSequenceService(db));

    private static async Task<Customer> CreateCustomerAsync(
        AppDbContext db,
        decimal creditLimit = 0m,
        string country = "Pakistan",
        string currency = "PKR")
    {
        var token = StockTestData.Token();
        var customer = new Customer
        {
            Code = $"CUST-{token}",
            Name = $"Customer {token}",
            CreditLimit = creditLimit,
            Country = country,
            CurrencyCode = currency,
            IsActive = true
        };

        db.Customers.Add(customer);
        await db.SaveChangesAsync();

        return customer;
    }

    private static async Task<UnitOfMeasure> CreateGrossUomAsync(AppDbContext db, Item item, decimal factor)
    {
        var uom = new UnitOfMeasure { Name = $"Gross-{StockTestData.Token()}" };
        db.UnitsOfMeasure.Add(uom);
        await db.SaveChangesAsync();

        db.ItemUoms.Add(new ItemUom
        {
            ItemId = item.Id,
            UomId = uom.Id,
            FactorToBase = factor
        });
        await db.SaveChangesAsync();

        return uom;
    }
}
