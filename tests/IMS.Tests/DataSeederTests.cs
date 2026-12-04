using IMS.Core.Constants;
using IMS.Core.Domain.Users;
using IMS.Service.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Tests;

public class DataSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesPermissionsRolesSettingsAndAdmin()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        await CreateSeeder(services).SeedAsync();

        var dbContext = services.GetRequiredService<AppDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<Role>>();
        var userManager = services.GetRequiredService<UserManager<User>>();

        Assert.Equal(PermissionNames.AllNames.Count, await dbContext.Permissions.CountAsync());
        Assert.Equal(DefaultRoles.AllNames.Count, await dbContext.Roles.CountAsync());

        foreach (var roleName in DefaultRoles.AllNames)
        {
            Assert.NotNull(await roleManager.FindByNameAsync(roleName));
        }

        var admin = await userManager.FindByNameAsync(TestServices.AdminUserName);
        Assert.NotNull(admin);
        Assert.True(admin!.IsActive);
        Assert.True(admin.MustChangePassword);
        Assert.True(await userManager.IsInRoleAsync(admin, DefaultRoles.Admin));

        var adminRole = await roleManager.FindByNameAsync(DefaultRoles.Admin);
        var adminPermissions = await roleManager.GetClaimsAsync(adminRole!);
        Assert.Equal(
            PermissionNames.AllNames.Count,
            adminPermissions.Count(c => c.Type == ImsClaimTypes.Permission));

        Assert.True(await dbContext.Settings.AnyAsync());
    }

    [Fact]
    public async Task SeedAsync_IsIdempotent()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        var seeder = CreateSeeder(services);
        await seeder.SeedAsync();
        await seeder.SeedAsync();

        var dbContext = services.GetRequiredService<AppDbContext>();

        Assert.Equal(PermissionNames.AllNames.Count, await dbContext.Permissions.CountAsync());
        Assert.Equal(DefaultRoles.AllNames.Count, await dbContext.Roles.CountAsync());
        Assert.Equal(1, await dbContext.Users.CountAsync());

        var adminRole = await dbContext.Roles.FirstAsync(r => r.Name == DefaultRoles.Admin);
        var adminClaims = await dbContext.RoleClaims
            .Where(c => c.RoleId == adminRole.Id && c.ClaimType == ImsClaimTypes.Permission)
            .CountAsync();
        Assert.Equal(PermissionNames.AllNames.Count, adminClaims);
    }

    private static DataSeeder CreateSeeder(IServiceProvider services) =>
        ActivatorUtilities.CreateInstance<DataSeeder>(services);
}
