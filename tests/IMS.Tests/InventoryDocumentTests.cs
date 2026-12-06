using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests;

/// <summary>
/// D6 documents: yearly document numbers (plan §8.7), stock adjustments and stock transfers
/// (plan §8.3). Posting must reach the stock ledger and the balance atomically.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class InventoryDocumentTests
{
    private readonly StockPostgresFixture _database;

    public InventoryDocumentTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Document_numbers_increase_within_a_year_and_restart_on_a_new_year()
    {
        using var db = _database.CreateContext();
        var service = new DocumentSequenceService(db);

        var first = await service.NextAsync("SEQ", "SEQ", new DateTime(2031, 5, 4));
        var second = await service.NextAsync("SEQ", "SEQ", new DateTime(2031, 5, 4));
        var nextYear = await service.NextAsync("SEQ", "SEQ", new DateTime(2032, 1, 1));

        Assert.Equal("SEQ-2031-0001", first);
        Assert.Equal("SEQ-2031-0002", second);
        Assert.Equal("SEQ-2032-0001", nextYear);

        var counter = await db.DocumentSequences
            .SingleAsync(s => s.DocType == "SEQ" && s.Year == 2031);

        Assert.Equal(2, counter.LastNumber);
    }

    [Fact]
    public async Task Adjustment_posts_a_ledger_movement_and_updates_the_balance()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var stock = new StockService(db, new SettingService(db));

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 10m,
            UnitCost = 5m,
            ReferenceType = "OpeningStock",
            ReferenceNo = "OPEN"
        });

        await db.SaveChangesAsync();

        var service = CreateAdjustmentService(db, stock);

        // Damaged stock is a write-off: the quantity entered is removed from the balance.
        var result = await service.PostAsync(
            warehouse.Id,
            StockAdjustmentReason.Damaged,
            "broken in transit",
            new[] { new AdjustmentLineInput(item.Id, 3m) },
            allowAboveThreshold: true);

        Assert.StartsWith("ADJ-", result.AdjustmentNo);
        Assert.Equal(1, result.LineCount);
        Assert.Equal(15m, result.TotalValue);

        var balance = await db.StockBalances
            .SingleAsync(b => b.ItemId == item.Id && b.WarehouseId == warehouse.Id);

        Assert.Equal(7m, balance.QtyOnHand);
        Assert.Equal(5m, balance.AvgCost);

        var movement = await db.StockMovements
            .SingleAsync(m => m.ReferenceType == "Adjustment" && m.ReferenceId == result.Id);

        Assert.Equal(MovementType.AdjustmentOut, movement.MovementType);
        Assert.Equal(-3m, movement.QtyBase);
        Assert.Equal(result.AdjustmentNo, movement.ReferenceNo);

        var details = await service.GetAsync(result.Id);

        Assert.NotNull(details);
        Assert.Equal("Damaged", details!.Reason);
        Assert.Equal("Posted", details.Status);
        Assert.Equal(-3m, Assert.Single(details.Lines).DiffQty);
    }

    [Fact]
    public async Task Opening_adjustment_adds_stock_at_the_entered_cost()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var stock = new StockService(db, new SettingService(db));
        var service = CreateAdjustmentService(db, stock);

        // The first stock entry for an item is recorded as an opening adjustment, not a count.
        var result = await service.PostAsync(
            warehouse.Id,
            StockAdjustmentReason.Opening,
            null,
            new[] { new AdjustmentLineInput(item.Id, 12m, 8m) },
            allowAboveThreshold: false);

        Assert.Equal(1, result.LineCount);
        Assert.Equal(96m, result.TotalValue);

        var balance = await db.StockBalances
            .SingleAsync(b => b.ItemId == item.Id && b.WarehouseId == warehouse.Id);

        Assert.Equal(12m, balance.QtyOnHand);
        Assert.Equal(8m, balance.AvgCost);

        var movement = await db.StockMovements
            .SingleAsync(m => m.ReferenceType == "Adjustment" && m.ReferenceId == result.Id);

        Assert.Equal(MovementType.AdjustmentIn, movement.MovementType);
        Assert.Equal(12m, movement.QtyBase);
        Assert.Equal(8m, movement.UnitCost);

        var details = await service.GetAsync(result.Id);

        Assert.Equal("Opening / Balance forward", details!.Reason);
        Assert.Equal(12m, Assert.Single(details.Lines).DiffQty);
    }

    [Fact]
    public async Task Adjustment_cannot_write_off_more_than_the_quantity_on_hand()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var stock = new StockService(db, new SettingService(db));
        var service = CreateAdjustmentService(db, stock);

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 4m,
            UnitCost = 2m,
            ReferenceType = "OpeningStock",
            ReferenceNo = "OPEN"
        });

        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<BusinessException>(() => service.PostAsync(
            warehouse.Id,
            StockAdjustmentReason.Theft,
            null,
            new[] { new AdjustmentLineInput(item.Id, 5m) },
            allowAboveThreshold: true));

        var balance = await db.StockBalances
            .SingleAsync(b => b.ItemId == item.Id && b.WarehouseId == warehouse.Id);

        Assert.Equal(4m, balance.QtyOnHand);
    }

    [Fact]
    public async Task Transfer_posts_immediately_and_moves_stock_at_the_source_cost()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var from = await StockTestData.CreateWarehouseAsync(db);
        var to = await StockTestData.CreateWarehouseAsync(db);

        var stock = new StockService(db, new SettingService(db));

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = from.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 10m,
            UnitCost = 5m,
            ReferenceType = "OpeningStock",
            ReferenceNo = "OPEN"
        });

        await db.SaveChangesAsync();

        var service = new StockTransferService(db, stock, new DocumentSequenceService(db));

        // The simplified screen posts directly; a partial quantity is allowed.
        var created = await service.CreateAsync(
            from.Id,
            to.Id,
            "replenish branch",
            new[] { new TransferLineInput(item.Id, 4m) });

        Assert.StartsWith("TRF-", created.TransferNo);

        var posted = await service.GetAsync(created.Id);

        Assert.NotNull(posted);
        Assert.Equal(StockDocumentStatus.Posted, posted!.Status);
        Assert.Equal(4m, posted.TotalQty);

        var balances = await db.StockBalances
            .Where(b => b.ItemId == item.Id)
            .ToDictionaryAsync(b => b.WarehouseId);

        Assert.Equal(6m, balances[from.Id].QtyOnHand);
        Assert.Equal(4m, balances[to.Id].QtyOnHand);
        Assert.Equal(5m, balances[to.Id].AvgCost);

        var movements = await db.StockMovements
            .Where(m => m.ReferenceType == "Transfer" && m.ReferenceId == created.Id)
            .OrderBy(m => m.Id)
            .ToListAsync();

        Assert.Equal(2, movements.Count);
        Assert.Equal(MovementType.TransferOut, movements[0].MovementType);
        Assert.Equal(-4m, movements[0].QtyBase);
        Assert.Equal(MovementType.TransferIn, movements[1].MovementType);
        Assert.Equal(4m, movements[1].QtyBase);
        Assert.Equal(5m, movements[1].UnitCost);

        Assert.Equal(5m, Assert.Single(posted.Lines).UnitCost);
    }

    [Fact]
    public async Task Transfer_cannot_move_more_than_the_source_quantity()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var from = await StockTestData.CreateWarehouseAsync(db);
        var to = await StockTestData.CreateWarehouseAsync(db);

        var stock = new StockService(db, new SettingService(db));

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = from.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 3m,
            UnitCost = 5m,
            ReferenceType = "OpeningStock",
            ReferenceNo = "OPEN"
        });

        await db.SaveChangesAsync();

        var service = new StockTransferService(db, stock, new DocumentSequenceService(db));
        var transfersBefore = await db.StockTransfers.CountAsync();

        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(
            from.Id,
            to.Id,
            null,
            new[] { new TransferLineInput(item.Id, 4m) }));

        var balances = await db.StockBalances
            .Where(b => b.ItemId == item.Id)
            .ToDictionaryAsync(b => b.WarehouseId);

        Assert.Equal(3m, balances[from.Id].QtyOnHand);
        Assert.False(balances.ContainsKey(to.Id));
        Assert.Equal(transfersBefore, await db.StockTransfers.CountAsync());
        Assert.Empty(await db.StockMovements
            .Where(m => m.ItemId == item.Id && m.ReferenceType == "Transfer")
            .ToListAsync());
    }

    [Fact]
    public async Task Stock_ledger_running_balance_starts_from_the_opening_balance()
    {
        using var db = _database.CreateContext();
        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        var stock = new StockService(db, new SettingService(db));

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.OpeningStock,
            QtyBase = 10m,
            UnitCost = 5m,
            Date = new DateTime(2033, 1, 10),
            ReferenceType = "OpeningStock",
            ReferenceNo = "OPEN"
        });

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.AdjustmentOut,
            QtyBase = -3m,
            Date = new DateTime(2033, 2, 5),
            ReferenceType = "Adjustment",
            ReferenceNo = "ADJ"
        });

        await stock.PostAsync(new StockPostingRequest
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            Type = MovementType.AdjustmentIn,
            QtyBase = 4m,
            UnitCost = 5m,
            Date = new DateTime(2033, 2, 10),
            ReferenceType = "Adjustment",
            ReferenceNo = "ADJ"
        });

        await db.SaveChangesAsync();

        var page = await new InventoryReportService(db).GetLedgerAsync(new StockLedgerQuery
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            From = new DateTime(2033, 2, 1),
            To = new DateTime(2033, 2, 28)
        });

        Assert.Equal(10m, page.OpeningBalance);
        Assert.Equal(11m, page.ClosingBalance);
        Assert.Equal(new[] { 7m, 11m }, page.Rows.Select(r => r.RunningBalance).ToArray());
    }

    private static StockAdjustmentService CreateAdjustmentService(
        AppDbContext dbContext,
        IStockService stock) =>
        new(
            dbContext,
            stock,
            new SettingService(dbContext),
            new DocumentSequenceService(dbContext));
}
