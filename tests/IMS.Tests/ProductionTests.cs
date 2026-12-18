using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Production;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// Bill of materials and production orders (plan §8.6 and §12): BOM versioning, immutability once
/// used, multi-level explosion with scrap %, cycle detection, and full production order flow
/// (Planned → Released → Issue/Return → Complete with scrap-absorbed unit cost).
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class ProductionTests
{
    private readonly StockPostgresFixture _database;

    public ProductionTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Multi_level_bom_explosion_calculates_scrap_and_detects_cycles()
    {
        using var db = _database.CreateContext();
        var rawStore = await StockTestData.CreateWarehouseAsync(db);
        var resin = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var dye = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var polybag = await StockTestData.CreateItemAsync(db, itemType: ItemType.Packaging);
        var blankBtn = await StockTestData.CreateItemAsync(db, itemType: ItemType.SemiFinished);
        var finishedBtn = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);

        var stock = CreateStockService(db);
        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = resin.Id,
            WarehouseId = rawStore.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 10m,
            UnitCost = 200m,
            Date = DateTime.Today,
            ReferenceType = "OPEN",
            ReferenceId = 1,
            ReferenceNo = "OPEN-1"
        });
        await db.SaveChangesAsync();

        var bomService = CreateBomService(db);

        // Semi-finished blank button (batch 1000): 12 kg resin (5% scrap), 0.5 kg dye (0% scrap)
        var semiBom = await bomService.CreateAsync(
            blankBtn.Id,
            outputQtyBase: 1000m,
            effectiveFrom: DateTime.Today,
            isActive: true,
            notes: "Moulded blank",
            lines: new[]
            {
                new BomLineInput(resin.Id, 12m, 5m),
                new BomLineInput(dye.Id, 0.5m, 0m)
            });

        // Finished button (batch 1000): 1000 blank buttons (2% scrap), 10 polybags (0% scrap)
        var fgBom = await bomService.CreateAsync(
            finishedBtn.Id,
            outputQtyBase: 1000m,
            effectiveFrom: DateTime.Today,
            isActive: true,
            notes: "Final packed button",
            lines: new[]
            {
                new BomLineInput(blankBtn.Id, 1000m, 2m),
                new BomLineInput(polybag.Id, 10m, 0m)
            });

        // Self-reference is rejected
        await Assert.ThrowsAsync<BusinessException>(() => bomService.CreateAsync(
            finishedBtn.Id,
            1000m,
            DateTime.Today,
            true,
            null,
            new[] { new BomLineInput(finishedBtn.Id, 1m, 0m) }));

        // Indirect cycle (resin -> finishedBtn, while finishedBtn -> blankBtn -> resin) is rejected
        await Assert.ThrowsAsync<BusinessException>(() => bomService.CreateAsync(
            blankBtn.Id,
            1000m,
            DateTime.Today,
            true,
            null,
            new[] { new BomLineInput(finishedBtn.Id, 10m, 0m) }));

        // Explode for 2000 Pcs finished buttons:
        // Level 1: blankBtn = 2000 * 1.02 = 2040, polybag = 20
        // Level 2: resin = 12 * (2040/1000) * 1.05 = 25.704, dye = 0.5 * 2.04 = 1.02
        var explosion = await bomService.ExplodeAsync(finishedBtn.Id, 2000m);

        Assert.Equal(fgBom.Id, explosion.RootBomId);
        Assert.Equal(4, explosion.Tree.Count);

        var resinReq = Assert.Single(explosion.RawMaterials, r => r.ItemId == resin.Id);
        Assert.Equal(25.704m, resinReq.TotalRequiredQtyBase);
        Assert.Equal(10m, resinReq.AvailableQtyBase);
        Assert.Equal(15.704m, resinReq.ShortageQtyBase);

        var dyeReq = Assert.Single(explosion.RawMaterials, r => r.ItemId == dye.Id);
        Assert.Equal(1.02m, dyeReq.TotalRequiredQtyBase);

        var bagReq = Assert.Single(explosion.RawMaterials, r => r.ItemId == polybag.Id);
        Assert.Equal(20m, bagReq.TotalRequiredQtyBase);

        // Versioning: creating v2 for blankBtn deactivates v1
        var semiV2 = await bomService.CreateNewVersionAsync(semiBom.Id);
        Assert.Equal(2, semiV2.Version);
        Assert.False((await bomService.GetAsync(semiBom.Id))!.IsActive);
        Assert.True((await bomService.GetAsync(semiV2.Id))!.IsActive);
    }

    [Fact]
    public async Task Production_order_lifecycle_issues_returns_completes_with_scrap_cost_and_locks_bom()
    {
        using var db = _database.CreateContext();
        var rawStore = await StockTestData.CreateWarehouseAsync(db);
        var fgStore = await StockTestData.CreateWarehouseAsync(db);
        var resin = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var dye = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var button = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);

        var stock = CreateStockService(db);
        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = resin.Id,
            WarehouseId = rawStore.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 100m,
            UnitCost = 200m,
            Date = DateTime.Today,
            ReferenceType = "OPEN",
            ReferenceId = 1,
            ReferenceNo = "OPEN-RESIN"
        });
        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = dye.Id,
            WarehouseId = rawStore.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 20m,
            UnitCost = 500m,
            Date = DateTime.Today,
            ReferenceType = "OPEN",
            ReferenceId = 2,
            ReferenceNo = "OPEN-DYE"
        });
        await db.SaveChangesAsync();

        var bomService = CreateBomService(db);
        var prodService = CreateProductionService(db);

        // Cannot create production order without an active BOM
        await Assert.ThrowsAsync<BusinessException>(() => prodService.CreateAsync(
            button.Id, 1000m, DateTime.Today, rawStore.Id, fgStore.Id, null, null));

        // Batch 1000: 10 kg resin (0% scrap) + 1 kg dye (0% scrap)
        var bom = await bomService.CreateAsync(
            button.Id,
            outputQtyBase: 1000m,
            effectiveFrom: DateTime.Today,
            isActive: true,
            notes: null,
            lines: new[]
            {
                new BomLineInput(resin.Id, 10m, 0m),
                new BomLineInput(dye.Id, 1m, 0m)
            });

        // Plan 2000 Pcs -> required: 20 kg resin, 2 kg dye
        var created = await prodService.CreateAsync(
            button.Id,
            plannedQtyBase: 2000m,
            orderDate: new DateTime(2034, 5, 1),
            sourceWarehouseId: rawStore.Id,
            outputWarehouseId: fgStore.Id,
            plannedStart: null,
            plannedEnd: null);

        Assert.StartsWith("PRD-", created.ProdNo);

        // BOM is now used in a production order -> editing is blocked
        await Assert.ThrowsAsync<BusinessException>(() => bomService.UpdateAsync(
            bom.Id, 1000m, DateTime.Today, true, null, new[] { new BomLineInput(resin.Id, 12m, 0m) }));

        // Material cannot be issued before starting the order (Planned -> InProgress).
        await Assert.ThrowsAsync<BusinessException>(() => prodService.IssueMaterialAsync(
            created.Id,
            new DateTime(2034, 5, 2),
            new[] { new ProductionMaterialIssueInput(resin.Id, 10m) }));

        await prodService.StartAsync(created.Id);

        // Excess issue (> 110% of 20 = 22) without remarks is rejected
        await Assert.ThrowsAsync<BusinessException>(() => prodService.IssueMaterialAsync(
            created.Id,
            new DateTime(2034, 5, 2),
            new[] { new ProductionMaterialIssueInput(resin.Id, 25m) }));

        // Issue 25 kg resin (with reason) @ 200 = 5,000 + 2 kg dye @ 500 = 1,000 -> total issued = 6,000
        await prodService.IssueMaterialAsync(
            created.Id,
            new DateTime(2034, 5, 2),
            new[]
            {
                new ProductionMaterialIssueInput(resin.Id, 25m),
                new ProductionMaterialIssueInput(dye.Id, 2m)
            },
            remarks: "Extra resin for mould purge");

        // Return 3 kg unused resin -> net resin = 22 kg * 200 = 4,400; net material cost = 4,400 + 1,000 = 5,400
        await prodService.ReturnMaterialAsync(
            created.Id,
            new DateTime(2034, 5, 3),
            new[] { new ProductionMaterialReturnInput(resin.Id, 3m) },
            remarks: "Unused resin returned");

        var inProgress = await prodService.GetAsync(created.Id);
        Assert.Equal(ProductionOrderStatus.InProgress, inProgress!.Status);
        Assert.Equal(5400m, inProgress.MaterialCost);

        // Complete with 1800 Good + 200 Scrap, Labor = 400, Overhead = 200
        // TotalCost = 5400 + 400 + 200 = 6000; UnitCost = 6000 / 1800 = 3.3333
        await prodService.CompleteAsync(
            created.Id,
            new DateTime(2034, 5, 4),
            goodQtyBase: 1800m,
            scrapQtyBase: 200m,
            laborCost: 400m,
            overheadCost: 200m,
            remarks: "Batch completed");

        var completed = await prodService.GetAsync(created.Id);
        Assert.Equal(ProductionOrderStatus.Completed, completed!.Status);
        Assert.Equal(5400m, completed.MaterialCost);
        Assert.Equal(6000m, completed.TotalCost);
        Assert.Equal(3.3333m, completed.UnitCost);
        Assert.Equal(90m, completed.YieldPercent);

        var resinRow = Assert.Single(completed.Materials, m => m.ItemId == resin.Id);
        Assert.Equal(22m, resinRow.NetIssuedQtyBase);
        Assert.Equal(2m, resinRow.VarianceQtyBase); // 22 - 20
        Assert.Equal(10m, resinRow.VariancePercent);

        // Stock balances updated accurately
        var resinBal = await stock.GetBalanceAsync(resin.Id, rawStore.Id);
        var dyeBal = await stock.GetBalanceAsync(dye.Id, rawStore.Id);
        var fgBal = await stock.GetBalanceAsync(button.Id, fgStore.Id);

        Assert.Equal(78m, resinBal!.QtyOnHand); // 100 - 25 + 3
        Assert.Equal(18m, dyeBal!.QtyOnHand);   // 20 - 2
        Assert.Equal(1800m, fgBal!.QtyOnHand);
        Assert.Equal(3.3333m, fgBal.AvgCost);
    }

    [Fact]
    public async Task Start_order_checks_bom_material_availability_and_blocks_shortage()
    {
        using var db = _database.CreateContext();
        var rawStore = await StockTestData.CreateWarehouseAsync(db);
        var fgStore = await StockTestData.CreateWarehouseAsync(db);
        var resin = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var button = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);

        var stock = CreateStockService(db);
        var bomService = CreateBomService(db);
        var prodService = CreateProductionService(db);

        // BOM for 1000 Pcs needs 10 kg resin. Order for 500 Pcs needs 5 kg resin.
        await bomService.CreateAsync(
            button.Id,
            1000m,
            DateTime.Today,
            true,
            null,
            new[] { new BomLineInput(resin.Id, 10m, 0m) });

        var order = await prodService.CreateAsync(
            button.Id, 500m, DateTime.Today, rawStore.Id, fgStore.Id, null, null);

        // Only 2 kg resin on hand (short by 3 kg) -> StartAsync must fail and keep status Planned.
        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = resin.Id,
            WarehouseId = rawStore.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 2m,
            UnitCost = 100m,
            Date = DateTime.Today,
            ReferenceType = "OPEN",
            ReferenceId = 1,
            ReferenceNo = "OPEN-PARTIAL"
        });
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<BusinessException>(() => prodService.StartAsync(order.Id));
        Assert.Contains(resin.Code, ex.Message);
        Assert.Equal(ProductionOrderStatus.Planned, (await prodService.GetAsync(order.Id))!.Status);

        // Add remaining 3 kg (total 5 kg available) -> StartAsync succeeds and moves to InProgress.
        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = resin.Id,
            WarehouseId = rawStore.Id,
            Type = MovementType.AdjustmentIn,
            QtyBase = 3m,
            UnitCost = 100m,
            Date = DateTime.Today,
            ReferenceType = "ADJ",
            ReferenceId = 1,
            ReferenceNo = "ADJ-REPLENISH"
        });
        await db.SaveChangesAsync();

        await prodService.StartAsync(order.Id);

        var started = await prodService.GetAsync(order.Id);
        Assert.Equal(ProductionOrderStatus.InProgress, started!.Status);
        Assert.NotNull(started.ReleasedAtUtc);
    }

    [Fact]
    public async Task Bom_create_options_exclude_items_that_already_have_a_bom()
    {
        using var db = _database.CreateContext();
        var resin = await StockTestData.CreateItemAsync(db, itemType: ItemType.RawMaterial);
        var withActiveBom = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);
        var withInactiveBom = await StockTestData.CreateItemAsync(db, itemType: ItemType.SemiFinished);
        var withoutBom = await StockTestData.CreateItemAsync(db, itemType: ItemType.Finished);

        var bomService = CreateBomService(db);

        await bomService.CreateAsync(
            withActiveBom.Id, 1000m, DateTime.Today, true, null,
            new[] { new BomLineInput(resin.Id, 5m, 0m) });

        await bomService.CreateAsync(
            withInactiveBom.Id, 1000m, DateTime.Today, false, null,
            new[] { new BomLineInput(resin.Id, 2m, 0m) });

        var available = await bomService.GetAvailableFinishedItemOptionsAsync();
        Assert.Contains(available, i => i.Id == withoutBom.Id);
        Assert.DoesNotContain(available, i => i.Id == withActiveBom.Id);
        Assert.DoesNotContain(available, i => i.Id == withInactiveBom.Id);
        Assert.DoesNotContain(available, i => i.Id == resin.Id);

        var activeBomItems = await bomService.GetItemsWithActiveBomOptionsAsync();
        Assert.Contains(activeBomItems, i => i.Id == withActiveBom.Id);
        Assert.DoesNotContain(activeBomItems, i => i.Id == withInactiveBom.Id);
        Assert.DoesNotContain(activeBomItems, i => i.Id == withoutBom.Id);

        Assert.True(await bomService.HasAnyBomAsync(withActiveBom.Id));
        Assert.True(await bomService.HasAnyBomAsync(withInactiveBom.Id));
        Assert.False(await bomService.HasAnyBomAsync(withoutBom.Id));

        var summary = await bomService.GetSummaryAsync();
        Assert.True(summary.ActiveBoms >= 1);
        Assert.True(summary.TotalVersions >= 2);
        Assert.True(summary.ItemsWithoutBom >= 1);
    }

    private static StockService CreateStockService(AppDbContext dbContext) =>
        new(dbContext, new SettingService(dbContext));

    private static BomService CreateBomService(AppDbContext dbContext) =>
        new(dbContext, new DocumentSequenceService(dbContext));

    private static ProductionOrderService CreateProductionService(AppDbContext dbContext)
    {
        var settings = new SettingService(dbContext);
        return new ProductionOrderService(
            dbContext,
            new StockService(dbContext, settings),
            new DocumentSequenceService(dbContext));
    }
}
