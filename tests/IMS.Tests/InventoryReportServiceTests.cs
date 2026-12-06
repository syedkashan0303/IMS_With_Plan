using IMS.Core.Domain.Inventory;
using IMS.Core.Domain.Masters;
using IMS.Service.Inventory;
using IMS.Tests.Infrastructure;

namespace IMS.Tests;

/// <summary>
/// Inventory report queries (stock on hand and low stock). They run against the real PostgreSQL
/// provider so a query that cannot be translated to SQL fails here instead of at runtime.
/// </summary>
[Collection(StockPostgresCollection.Name)]
public class InventoryReportServiceTests
{
    private readonly StockPostgresFixture _database;

    public InventoryReportServiceTests(StockPostgresFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Stock_on_hand_returns_rows_and_matching_summary()
    {
        using var db = _database.CreateContext();

        var category = new ItemCategory { Name = $"Category {StockTestData.Token()}" };
        db.ItemCategories.Add(category);

        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        db.StockBalances.Add(new StockBalance
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            QtyOnHand = 25m,
            AvgCost = 4m
        });

        item.CategoryId = category.Id;
        await db.SaveChangesAsync();

        var service = new InventoryReportService(db);
        var query = new StockOnHandQuery { Search = item.Code };

        var page = await service.GetStockOnHandAsync(query, includeCost: true);

        Assert.Equal(1, page.TotalCount);
        var row = Assert.Single(page);
        Assert.Equal(item.Code, row.Code);
        Assert.Equal(category.Name, row.Category);
        Assert.Equal(warehouse.Id, row.WarehouseId);
        Assert.Equal(warehouse.Name, row.Warehouse);
        Assert.Equal(25m, row.QtyOnHand);
        Assert.Equal(4m, row.AvgCost);
        Assert.Equal(100m, row.Value);

        var summary = await service.GetStockOnHandSummaryAsync(query, includeCost: true);
        Assert.Equal(1, summary.ItemCount);
        Assert.Equal(25m, summary.TotalQty);
        Assert.Equal(100m, summary.TotalValue);

        var withoutCost = await service.GetStockOnHandAsync(query, includeCost: false);
        var hiddenRow = Assert.Single(withoutCost);
        Assert.Equal(0m, hiddenRow.AvgCost);
        Assert.Equal(0m, hiddenRow.Value);

        var hiddenSummary = await service.GetStockOnHandSummaryAsync(query, includeCost: false);
        Assert.Equal(0m, hiddenSummary.TotalValue);
    }

    [Fact]
    public async Task Stock_on_hand_hides_rows_whose_balance_is_zero()
    {
        using var db = _database.CreateContext();

        var item = await StockTestData.CreateItemAsync(db);
        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        db.StockBalances.Add(new StockBalance
        {
            ItemId = item.Id,
            WarehouseId = warehouse.Id,
            QtyOnHand = 0m,
            AvgCost = 4m
        });

        await db.SaveChangesAsync();

        var service = new InventoryReportService(db);
        var query = new StockOnHandQuery { Search = item.Code };

        var page = await service.GetStockOnHandAsync(query, includeCost: true);
        var summary = await service.GetStockOnHandSummaryAsync(query, includeCost: true);

        Assert.Equal(0, page.TotalCount);
        Assert.Equal(0, summary.ItemCount);
        Assert.Equal(0m, summary.TotalQty);
    }

    [Fact]
    public async Task Stock_on_hand_summary_is_zero_for_unknown_search()
    {
        using var db = _database.CreateContext();
        var service = new InventoryReportService(db);

        var summary = await service.GetStockOnHandSummaryAsync(
            new StockOnHandQuery { Search = $"missing-{StockTestData.Token()}" },
            includeCost: true);

        Assert.Equal(0, summary.ItemCount);
        Assert.Equal(0m, summary.TotalQty);
        Assert.Equal(0m, summary.TotalValue);
    }

    [Theory]
    [InlineData("code", "asc")]
    [InlineData("code", "desc")]
    [InlineData("name", "desc")]
    [InlineData("category", "asc")]
    [InlineData("warehouse", "desc")]
    [InlineData("qtyOnHand", "desc")]
    [InlineData("avgCost", "desc")]
    [InlineData("value", "desc")]
    public async Task Stock_on_hand_sorting_is_translatable(string sortColumn, string sortDirection)
    {
        using var db = _database.CreateContext();
        var service = new InventoryReportService(db);

        var page = await service.GetStockOnHandAsync(
            new StockOnHandQuery
            {
                SortColumn = sortColumn,
                SortDirection = sortDirection,
                PageSize = 5
            },
            includeCost: true);

        Assert.NotNull(page);
    }

    [Fact]
    public async Task Low_stock_includes_items_without_balance_and_excludes_items_above_reorder_level()
    {
        using var db = _database.CreateContext();

        var category = new ItemCategory { Name = $"Category {StockTestData.Token()}" };
        db.ItemCategories.Add(category);
        await db.SaveChangesAsync();

        var warehouse = await StockTestData.CreateWarehouseAsync(db);

        // No balance row at all: quantity is treated as zero, so it is low stock.
        var noBalance = await StockTestData.CreateItemAsync(db);
        noBalance.CategoryId = category.Id;
        noBalance.ReorderLevel = 5m;
        noBalance.ReorderQty = 20m;

        // Balance below the reorder level.
        var below = await StockTestData.CreateItemAsync(db);
        below.CategoryId = category.Id;
        below.ReorderLevel = 5m;
        below.ReorderQty = 10m;

        // Balance above the reorder level: must not appear.
        var above = await StockTestData.CreateItemAsync(db);
        above.CategoryId = category.Id;
        above.ReorderLevel = 5m;

        await db.SaveChangesAsync();

        db.StockBalances.AddRange(
            new StockBalance { ItemId = below.Id, WarehouseId = warehouse.Id, QtyOnHand = 3m, AvgCost = 1m },
            new StockBalance { ItemId = above.Id, WarehouseId = warehouse.Id, QtyOnHand = 100m, AvgCost = 1m });
        await db.SaveChangesAsync();

        var service = new InventoryReportService(db);

        var page = await service.GetLowStockAsync(new LowStockQuery
        {
            CategoryId = category.Id,
            PageSize = 50
        });

        Assert.Equal(2, page.TotalCount);

        var quantityByCode = page.ToDictionary(r => r.Code, r => r.QtyOnHand);
        Assert.Equal(0m, quantityByCode[noBalance.Code]);
        Assert.Equal(3m, quantityByCode[below.Code]);
        Assert.False(quantityByCode.ContainsKey(above.Code));

        var zeroRow = page.Single(r => r.Code == noBalance.Code);
        Assert.Equal(5m, zeroRow.ReorderLevel);
        Assert.Equal(20m, zeroRow.ReorderQty);
        Assert.Equal(category.Name, zeroRow.Category);
        Assert.Equal(noBalance.BaseUom!.Name, zeroRow.BaseUom);

        var top = await service.GetLowStockItemsAsync(1);
        Assert.Single(top);
    }

    [Fact]
    public async Task Low_stock_search_and_sort_stay_translatable()
    {
        using var db = _database.CreateContext();

        var category = new ItemCategory { Name = $"Category {StockTestData.Token()}" };
        db.ItemCategories.Add(category);
        await db.SaveChangesAsync();

        var item = await StockTestData.CreateItemAsync(db);
        item.CategoryId = category.Id;
        item.ReorderLevel = 10m;
        await db.SaveChangesAsync();

        var service = new InventoryReportService(db);

        var page = await service.GetLowStockAsync(new LowStockQuery
        {
            Search = item.Code,
            SortColumn = "qtyOnHand",
            SortDirection = "desc"
        });

        var row = Assert.Single(page);
        Assert.Equal(item.Code, row.Code);
    }

    [Theory]
    [InlineData("code", "asc")]
    [InlineData("code", "desc")]
    [InlineData("name", "asc")]
    [InlineData("qtyOnHand", "asc")]
    [InlineData("qtyOnHand", "desc")]
    [InlineData("reorderLevel", "asc")]
    [InlineData("reorderQty", "desc")]
    public async Task Low_stock_sorting_is_translatable(string sortColumn, string sortDirection)
    {
        using var db = _database.CreateContext();
        var service = new InventoryReportService(db);

        var page = await service.GetLowStockAsync(new LowStockQuery
        {
            SortColumn = sortColumn,
            SortDirection = sortDirection,
            PageSize = 5
        });

        Assert.NotNull(page);
    }
}
