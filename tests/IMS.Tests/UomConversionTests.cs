using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using IMS.Service.Masters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Tests;

public class UomConversionTests
{
    [Fact]
    public async Task One_gross_converts_to_144_pieces()
    {
        await using var provider = TestServices.Build();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (pcs, dozen, gross) = await SeedUnitsAsync(db);
        var item = await CreateButtonItemAsync(db, pcs, dozen, gross);

        var service = new UomService(db);

        var toPieces = await service.ConvertAsync(item.Id, gross.Id, pcs.Id, 1m);
        Assert.Equal(144m, toPieces.ConvertedQuantity);
        Assert.Equal(144m, toPieces.BaseQuantity);
        Assert.Equal(144m, toPieces.FromFactorToBase);

        var toGross = await service.ConvertAsync(item.Id, pcs.Id, gross.Id, 288m);
        Assert.Equal(2m, toGross.ConvertedQuantity);

        var toDozen = await service.ConvertAsync(item.Id, gross.Id, dozen.Id, 1m);
        Assert.Equal(12m, toDozen.ConvertedQuantity);
    }

    [Fact]
    public async Task Converting_a_unit_without_a_conversion_is_rejected()
    {
        await using var provider = TestServices.Build();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (pcs, dozen, gross) = await SeedUnitsAsync(db);
        var bag = new UnitOfMeasure { Name = "Bag" };
        db.Add(bag);
        await db.SaveChangesAsync();

        var item = await CreateButtonItemAsync(db, pcs, dozen, gross);
        var service = new UomService(db);

        await Assert.ThrowsAsync<BusinessException>(
            () => service.ConvertAsync(item.Id, bag.Id, pcs.Id, 1m));
    }

    [Fact]
    public async Task Creating_an_item_keeps_the_base_factor_at_one()
    {
        await using var provider = TestServices.Build();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (pcs, dozen, _) = await SeedUnitsAsync(db);
        var service = new ItemService(db);

        var id = await service.CreateAsync(new ItemSaveRequest
        {
            Code = "BTN-4H",
            Name = "4 Hole Button",
            ItemType = ItemType.Finished,
            BaseUomId = pcs.Id,
            UomConversions = new List<ItemUomInput>
            {
                new(dozen.Id, 12m),
                new(pcs.Id, 24m)
            }
        });

        var saved = await db.Items
            .Include(i => i.UomConversions)
            .FirstAsync(i => i.Id == id);

        Assert.Equal(1m, saved.UomConversions.Single(c => c.UomId == pcs.Id).FactorToBase);
        Assert.Equal(12m, saved.UomConversions.Single(c => c.UomId == dozen.Id).FactorToBase);

        var edit = await service.GetForEditAsync(id);
        Assert.NotNull(edit);
        Assert.Equal(2, edit!.UomConversions.Count);

        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(new ItemSaveRequest
        {
            Code = "BTN-4H",
            Name = "Duplicate code",
            BaseUomId = pcs.Id
        }));
    }

    [Fact]
    public async Task Deleting_a_unit_in_use_is_rejected()
    {
        await using var provider = TestServices.Build();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (pcs, dozen, gross) = await SeedUnitsAsync(db);
        await CreateButtonItemAsync(db, pcs, dozen, gross);

        var service = new UomService(db);

        await Assert.ThrowsAsync<BusinessException>(() => service.DeleteAsync(pcs.Id));
    }

    private static async Task<(UnitOfMeasure Pcs, UnitOfMeasure Dozen, UnitOfMeasure Gross)> SeedUnitsAsync(
        AppDbContext db)
    {
        var pcs = new UnitOfMeasure { Name = "Pcs" };
        var dozen = new UnitOfMeasure { Name = "Dozen" };
        var gross = new UnitOfMeasure { Name = "Gross" };

        db.AddRange(pcs, dozen, gross);
        await db.SaveChangesAsync();

        return (pcs, dozen, gross);
    }

    private static async Task<Item> CreateButtonItemAsync(
        AppDbContext db,
        UnitOfMeasure pcs,
        UnitOfMeasure dozen,
        UnitOfMeasure gross)
    {
        var item = new Item
        {
            Code = "BTN-24L",
            Name = "Blank Button 24L",
            ItemType = ItemType.Finished,
            BaseUomId = pcs.Id
        };

        item.UomConversions.Add(new ItemUom { UomId = pcs.Id, FactorToBase = 1m });
        item.UomConversions.Add(new ItemUom { UomId = dozen.Id, FactorToBase = 12m });
        item.UomConversions.Add(new ItemUom { UomId = gross.Id, FactorToBase = 144m });

        db.Items.Add(item);
        await db.SaveChangesAsync();

        return item;
    }
}
