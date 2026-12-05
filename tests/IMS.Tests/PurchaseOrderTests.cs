using IMS.Core.Constants;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Purchase;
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
        Assert.Equal(PurchaseOrderStatus.Draft, details!.Status);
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
            var created = await service.CreateAsync(
                supplier.Id,
                DateTime.Today,
                null,
                null,
                new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 5m, 100m, 0m) });

            var order = await db.PurchaseOrders.SingleAsync(p => p.Id == created.Id);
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
            secondOrder.CreatedByUserId = 7;
            await db.SaveChangesAsync();

            await service.ApproveAsync(second.Id, 7);

            Assert.Equal(PurchaseOrderStatus.Approved, (await service.GetAsync(second.Id))!.Status);
        }
        finally
        {
            await settings.SetAsync(SettingNames.PurchaseRequireSeparateApprover, "true");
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

        await service.UpdateAsync(
            created.Id,
            supplier.Id,
            DateTime.Today,
            null,
            "edited",
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 7m, 50m, 0m) });

        var updated = await service.GetAsync(created.Id);

        Assert.Equal(7m, Assert.Single(updated!.Lines).Qty);
        Assert.Equal(350m, updated.Total);

        await service.ApproveAsync(created.Id, 99);

        await Assert.ThrowsAsync<BusinessException>(() => service.UpdateAsync(
            created.Id,
            supplier.Id,
            DateTime.Today,
            null,
            null,
            new[] { new PurchaseOrderLineInput(item.Id, item.BaseUomId, 1m, 50m, 0m) }));

        await service.CancelAsync(created.Id);

        Assert.Equal(PurchaseOrderStatus.Cancelled, (await service.GetAsync(created.Id))!.Status);

        await Assert.ThrowsAsync<BusinessException>(() => service.CancelAsync(created.Id));
    }

    private static PurchaseOrderService CreateService(AppDbContext dbContext) =>
        new(dbContext, new DocumentSequenceService(dbContext), new SettingService(dbContext));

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
