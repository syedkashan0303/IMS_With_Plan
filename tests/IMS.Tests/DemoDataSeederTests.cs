using IMS.Core.Constants;
using IMS.Core.Domain.Users;
using IMS.Service.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Tests;

public class DemoDataSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesRealisticMasterDataForEveryModule()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        await SeedAsync(services);
        await CreateDemoSeeder(services).SeedAsync();

        var dbContext = services.GetRequiredService<AppDbContext>();

        Assert.True(await dbContext.Warehouses.CountAsync() >= 4);
        Assert.True(await dbContext.ItemCategories.CountAsync() >= 10);
        Assert.True(await dbContext.Items.CountAsync() >= 25);
        Assert.True(await dbContext.Suppliers.CountAsync() >= 8);
        Assert.True(await dbContext.Customers.CountAsync() >= 8);

        // The administrator plus the five seeded demo users.
        Assert.Equal(6, await dbContext.Users.CountAsync());

        // Every item has a base unit; the catalogue does not contain dangling master references.
        Assert.False(await dbContext.Items.AnyAsync(i => i.BaseUomId == 0));
        Assert.False(await dbContext.Items.AnyAsync(i => i.CategoryId == null));
        Assert.False(await dbContext.Suppliers.AnyAsync(s => s.Code == string.Empty));
        Assert.False(await dbContext.Customers.AnyAsync(c => c.Code == string.Empty));

        // Buttons are kept in Pcs and converted to the Gross exactly like the plan requires (1 Gross = 144 Pcs).
        var button = await dbContext.Items
            .Include(i => i.UomConversions)
            .ThenInclude(c => c.Uom)
            .FirstAsync(i => i.Code == "BTN-PL-18L-WHT");

        var uomNames = button.UomConversions.Select(c => c.Uom!.Name).ToList();
        Assert.Contains("Pcs", uomNames);
        Assert.Contains("Dozen", uomNames);
        Assert.Contains("Gross", uomNames);
        Assert.Equal(144m, button.UomConversions.First(c => c.Uom!.Name == "Gross").FactorToBase);
        Assert.Equal(12m, button.UomConversions.First(c => c.Uom!.Name == "Dozen").FactorToBase);

        // Resin is bought by the carton and issued in Kg.
        var resin = await dbContext.Items
            .Include(i => i.UomConversions)
            .ThenInclude(c => c.Uom)
            .FirstAsync(i => i.Code == "RM-RSN-ABS-NAT");

        Assert.Equal(25m, resin.UomConversions.First(c => c.Uom!.Name == "Carton").FactorToBase);

        // Demo users exist with their operational roles and a known password.
        var userManager = services.GetRequiredService<UserManager<User>>();
        var storeKeeper = await userManager.FindByEmailAsync("store.keeper@buttoncompany.local");
        Assert.NotNull(storeKeeper);
        Assert.True(storeKeeper!.IsActive);
        Assert.False(storeKeeper.MustChangePassword);
        Assert.True(await userManager.IsInRoleAsync(storeKeeper, DefaultRoles.StoreKeeper));
        Assert.True(await userManager.CheckPasswordAsync(storeKeeper, "Demo@12345"));

        var accountant = await userManager.FindByEmailAsync("accounts@buttoncompany.local");
        Assert.NotNull(accountant);
        Assert.True(await userManager.IsInRoleAsync(accountant!, DefaultRoles.Accountant));
    }

    [Fact]
    public async Task SeedAsync_IsIdempotent()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        await SeedAsync(services);

        var seeder = CreateDemoSeeder(services);
        await seeder.SeedAsync();

        var dbContext = services.GetRequiredService<AppDbContext>();
        var warehouses = await dbContext.Warehouses.CountAsync();
        var categories = await dbContext.ItemCategories.CountAsync();
        var items = await dbContext.Items.CountAsync();
        var suppliers = await dbContext.Suppliers.CountAsync();
        var customers = await dbContext.Customers.CountAsync();
        var users = await dbContext.Users.CountAsync();

        await seeder.SeedAsync();

        Assert.Equal(warehouses, await dbContext.Warehouses.CountAsync());
        Assert.Equal(categories, await dbContext.ItemCategories.CountAsync());
        Assert.Equal(items, await dbContext.Items.CountAsync());
        Assert.Equal(suppliers, await dbContext.Suppliers.CountAsync());
        Assert.Equal(customers, await dbContext.Customers.CountAsync());
        Assert.Equal(users, await dbContext.Users.CountAsync());
    }

    private static async Task SeedAsync(IServiceProvider services) =>
        await ActivatorUtilities.CreateInstance<DataSeeder>(services).SeedAsync();

    private static DemoDataSeeder CreateDemoSeeder(IServiceProvider services) =>
        ActivatorUtilities.CreateInstance<DemoDataSeeder>(services);
}
