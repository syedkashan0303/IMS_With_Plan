using IMS.Core.Constants;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// Stock ledger and weighted average cost rules (plan §6 and §12). These tests run against a real
/// local PostgreSQL database (see <see cref="StockPostgresFixture"/>) so transactions, unique indexes
/// and the concurrency token behave exactly as in production.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class StockServiceTests
{
    private static readonly DateTime MovementDate = new(2026, 12, 5);

    private readonly StockPostgresFixture _database;

    public StockServiceTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Stock_in_creates_balance_and_ledger_row()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        var cost = await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.OpeningStock, 100m, 200m));
        await db.SaveChangesAsync();

        var balance = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.NotNull(balance);
        Assert.Equal(100m, balance!.QtyOnHand);
        Assert.Equal(200m, balance.AvgCost);
        Assert.Equal(200m, cost);

        var movement = await db.StockMovements.SingleAsync(
            m => m.WarehouseId == warehouse.Id && m.ItemId == item.Id);
        Assert.Equal(MovementType.OpeningStock, movement.MovementType);
        Assert.Equal(100m, movement.QtyBase);
        Assert.Equal(200m, movement.UnitCost);
        Assert.Equal(MovementDate, movement.MovementDate);
    }

    [Fact]
    public async Task Second_stock_in_recalculates_weighted_average()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 200m));
        await db.SaveChangesAsync();

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 220m));
        await db.SaveChangesAsync();

        var balance = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(200m, balance!.QtyOnHand);
        Assert.Equal(210m, balance.AvgCost);
    }

    [Fact]
    public async Task Stock_out_uses_current_average_and_keeps_it()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 200m));
        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 220m));
        await db.SaveChangesAsync();

        var cost = await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.SaleIssue, -50m, 0m));
        await db.SaveChangesAsync();

        var balance = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(150m, balance!.QtyOnHand);
        Assert.Equal(210m, balance.AvgCost);
        Assert.Equal(210m, cost);

        var outMovement = await db.StockMovements.SingleAsync(
            m => m.WarehouseId == warehouse.Id && m.ItemId == item.Id && m.QtyBase < 0);
        Assert.Equal(210m, outMovement.UnitCost);
    }

    [Fact]
    public async Task Stock_out_below_zero_is_blocked_by_default()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 200m));
        await db.SaveChangesAsync();

        // Make the test independent of execution order: another test may have enabled the setting.
        await new SettingService(db).SetAsync(SettingNames.AllowNegativeStock, "false");

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.SaleIssue, -150m, 0m)));

        Assert.Contains("insufficient", exception.Message, StringComparison.OrdinalIgnoreCase);

        await db.SaveChangesAsync();

        var balance = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(100m, balance!.QtyOnHand);
        Assert.Equal(1, await db.StockMovements.CountAsync(
            m => m.WarehouseId == warehouse.Id && m.ItemId == item.Id));
    }

    [Fact]
    public async Task Negative_stock_is_allowed_when_the_setting_is_enabled()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var settings = new SettingService(db);
        await settings.SetAsync(SettingNames.AllowNegativeStock, "true");

        var stock = CreateService(db);

        try
        {
            await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.AdjustmentOut, -10m, 0m));
            await db.SaveChangesAsync();

            var balance = await stock.GetBalanceAsync(item.Id, warehouse.Id);
            Assert.Equal(-10m, balance!.QtyOnHand);
        }
        finally
        {
            // Restore the default so other tests in the shared database are not affected.
            await settings.SetAsync(SettingNames.AllowNegativeStock, "false");
        }
    }

    [Fact]
    public async Task Zero_quantity_is_rejected()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.AdjustmentIn, 0m, 10m)));

        Assert.Contains("zero", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Average_cost_resets_after_stock_reaches_zero()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 200m));
        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.SaleIssue, -100m, 0m));
        await db.SaveChangesAsync();

        var emptied = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(0m, emptied!.QtyOnHand);
        Assert.Equal(200m, emptied.AvgCost);

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 100m, 250m));
        await db.SaveChangesAsync();

        var restocked = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(100m, restocked!.QtyOnHand);
        Assert.Equal(250m, restocked.AvgCost);
    }

    [Fact]
    public async Task Reversal_movement_brings_quantity_back_to_zero()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var stock = CreateService(db);

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.OpeningStock, 100m, 200m));
        await db.SaveChangesAsync();

        await stock.PostAsync(Request(item.Id, warehouse.Id, MovementType.AdjustmentOut, -100m, 0m));
        await db.SaveChangesAsync();

        var balance = await stock.GetBalanceAsync(item.Id, warehouse.Id);
        Assert.Equal(0m, balance!.QtyOnHand);
        Assert.Equal(200m, balance.AvgCost);

        var movements = await db.StockMovements
            .Where(m => m.WarehouseId == warehouse.Id && m.ItemId == item.Id)
            .OrderBy(m => m.Id)
            .ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.Equal(0m, movements.Sum(m => m.QtyBase));
    }

    [Fact]
    public async Task Concurrent_posting_of_the_same_balance_fails_for_the_stale_writer()
    {
        using var db1 = _database.CreateContext();
        using var db2 = _database.CreateContext();

        var item = await StockTestData.CreateItemAsync(db1);
        var warehouse = await StockTestData.CreateWarehouseAsync(db1);

        var stock1 = CreateService(db1);

        await stock1.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 10m, 100m));
        await db1.SaveChangesAsync();

        // The second context reads version 1 and will keep that original value in its UPDATE.
        var staleBalance = await db2.StockBalances.SingleAsync(
            b => b.ItemId == item.Id && b.WarehouseId == warehouse.Id);

        Assert.Equal(1, staleBalance.Version);

        await stock1.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 5m, 100m));
        await db1.SaveChangesAsync();

        var stock2 = CreateService(db2);
        await stock2.PostAsync(Request(item.Id, warehouse.Id, MovementType.PurchaseReceipt, 5m, 100m));

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
    }

    private static StockService CreateService(AppDbContext dbContext) =>
        new(dbContext, new SettingService(dbContext));

    private static StockPostingRequest Request(
        int itemId,
        int warehouseId,
        MovementType type,
        decimal quantity,
        decimal unitCost) => new()
    {
        ItemId = itemId,
        WarehouseId = warehouseId,
        Type = type,
        QtyBase = quantity,
        UnitCost = unitCost,
        Date = MovementDate,
        ReferenceType = "Test"
    };
}
