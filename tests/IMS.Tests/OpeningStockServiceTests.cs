using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// Opening stock rules (plan §8.3): one-time posting per item and warehouse, server-side validation,
/// savepoint on failure and protection against two users posting the same count at once.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class OpeningStockServiceTests
{
    private readonly StockPostgresFixture _database;

    public OpeningStockServiceTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Posting_opening_stock_creates_balances_and_movements()
    {
        using var db = _database.CreateContext();
        var firstItem = await StockTestData.CreateItemAsync(db);
        var secondItem = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var service = CreateService(db);

        var count = await service.PostAsync(
            warehouse.Id,
            new[]
            {
                new OpeningStockLineInput(firstItem.Id, 10m, 5m),
                new OpeningStockLineInput(secondItem.Id, 20m, 7m)
            });

        Assert.Equal(2, count);

        var balances = await db.StockBalances
            .Where(b => b.WarehouseId == warehouse.Id)
            .ToDictionaryAsync(b => b.ItemId);

        Assert.Equal(10m, balances[firstItem.Id].QtyOnHand);
        Assert.Equal(5m, balances[firstItem.Id].AvgCost);
        Assert.Equal(20m, balances[secondItem.Id].QtyOnHand);
        Assert.Equal(7m, balances[secondItem.Id].AvgCost);

        var movements = await db.StockMovements
            .Where(m => m.WarehouseId == warehouse.Id)
            .ToListAsync();

        Assert.Equal(2, movements.Count);
        Assert.All(movements, movement =>
        {
            Assert.Equal(MovementType.OpeningStock, movement.MovementType);
            Assert.Equal("OpeningStock", movement.ReferenceType);
        });

        var entry = await service.GetEntryAsync(warehouse.Id);
        Assert.Equal(warehouse.Name, entry.WarehouseName);

        var postedRows = entry.Rows
            .Where(r => r.ItemId == firstItem.Id || r.ItemId == secondItem.Id)
            .ToList();

        Assert.Equal(2, postedRows.Count);
        Assert.All(postedRows, row => Assert.True(row.IsPosted));
    }

    [Fact]
    public async Task Opening_stock_cannot_be_posted_twice_for_the_same_item_and_warehouse()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var service = CreateService(db);

        await service.PostAsync(warehouse.Id, new[] { new OpeningStockLineInput(item.Id, 10m, 5m) });

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => service.PostAsync(warehouse.Id, new[] { new OpeningStockLineInput(item.Id, 5m, 5m) }));

        Assert.Contains("already posted", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await db.StockMovements.CountAsync(
            m => m.WarehouseId == warehouse.Id && m.ItemId == item.Id));
    }

    [Fact]
    public async Task Empty_entry_is_rejected()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => service.PostAsync(warehouse.Id, new[] { new OpeningStockLineInput(item.Id, 0m, 5m) }));

        Assert.Contains("at least one", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Negative_opening_quantity_is_rejected()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => service.PostAsync(warehouse.Id, new[] { new OpeningStockLineInput(item.Id, -1m, 5m) }));

        Assert.Contains("cannot be negative", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Inactive_item_is_rejected()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db, isActive: false);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => service.PostAsync(warehouse.Id, new[] { new OpeningStockLineInput(item.Id, 10m, 5m) }));

        Assert.Contains("inactive", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Failure_midway_rolls_back_the_whole_entry()
    {
        using var db = _database.CreateContext();
        var firstItem = await StockTestData.CreateItemAsync(db);
        var secondItem = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var inner = new StockService(db, new SettingService(db));
        var service = new OpeningStockService(db, new FailingSecondLineStockService(inner));

        var exception = await Assert.ThrowsAsync<BusinessException>(
            () => service.PostAsync(
                warehouse.Id,
                new[]
                {
                    new OpeningStockLineInput(firstItem.Id, 10m, 5m),
                    new OpeningStockLineInput(secondItem.Id, 20m, 7m)
                }));

        Assert.Equal("Simulated failure.", exception.Message);

        using var verify = _database.CreateContext();
        Assert.Equal(0, await verify.StockMovements.CountAsync(m => m.WarehouseId == warehouse.Id));
        Assert.Equal(0, await verify.StockBalances.CountAsync(b => b.WarehouseId == warehouse.Id));
    }

    [Fact]
    public async Task Two_users_posting_the_same_count_have_exactly_one_winner()
    {
        using var firstDb = _database.CreateContext();
        using var secondDb = _database.CreateContext();

        var item = await StockTestData.CreateItemAsync(firstDb);
        var warehouse = await StockTestData.CreateWarehouseAsync(firstDb);

        var lines = new[] { new OpeningStockLineInput(item.Id, 10m, 5m) };

        var first = CreateService(firstDb).PostAsync(warehouse.Id, lines);
        var second = CreateService(secondDb).PostAsync(warehouse.Id, lines);

        var results = await Task.WhenAll(CaptureAsync(first), CaptureAsync(second));

        Assert.Equal(1, results.Count(result => result is null));
        Assert.Equal(1, results.Count(result => result is BusinessException));

        using var verify = _database.CreateContext();
        Assert.Equal(1, await verify.StockMovements.CountAsync(m => m.WarehouseId == warehouse.Id));
        Assert.Equal(
            10m,
            (await verify.StockBalances.SingleAsync(
                b => b.WarehouseId == warehouse.Id && b.ItemId == item.Id)).QtyOnHand);
    }

    private static OpeningStockService CreateService(AppDbContext dbContext) =>
        new(dbContext, new StockService(dbContext, new SettingService(dbContext)));

    private static async Task<Exception?> CaptureAsync(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private sealed class FailingSecondLineStockService : IStockService
    {
        private readonly IStockService _inner;
        private int _calls;

        public FailingSecondLineStockService(IStockService inner)
        {
            _inner = inner;
        }

        public Task<decimal> PostAsync(StockPostingRequest request, CancellationToken cancellationToken = default)
        {
            _calls++;

            return _calls == 2
                ? Task.FromException<decimal>(new BusinessException("Simulated failure."))
                : _inner.PostAsync(request, cancellationToken);
        }

        public Task<StockBalanceSnapshot?> GetBalanceAsync(
            int itemId,
            int warehouseId,
            CancellationToken cancellationToken = default) =>
            _inner.GetBalanceAsync(itemId, warehouseId, cancellationToken);
    }
}
