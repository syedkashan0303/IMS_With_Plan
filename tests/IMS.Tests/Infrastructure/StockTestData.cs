using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Service.Data;

namespace IMS.Tests.Infrastructure;

/// <summary>Creates realistic master rows (unit, item, warehouse) for stock tests.</summary>
internal static class StockTestData
{
    public static string Token() => Guid.NewGuid().ToString("N")[..10];

    public static async Task<Item> CreateItemAsync(
        AppDbContext dbContext,
        bool isActive = true,
        ItemType itemType = ItemType.Finished)
    {
        var token = Token();

        var uom = new UnitOfMeasure { Name = $"UOM-{token}" };
        var item = new Item
        {
            Code = $"ITEM-{token}",
            Name = $"Test item {token}",
            ItemType = itemType,
            BaseUom = uom,
            IsActive = isActive
        };

        dbContext.Items.Add(item);
        await dbContext.SaveChangesAsync();

        return item;
    }

    public static async Task<Warehouse> CreateWarehouseAsync(AppDbContext dbContext)
    {
        var token = Token();
        var warehouse = new Warehouse { Name = $"Warehouse {token}", Type = WarehouseType.FinishedGoods };

        dbContext.Warehouses.Add(warehouse);
        await dbContext.SaveChangesAsync();

        return warehouse;
    }
}
