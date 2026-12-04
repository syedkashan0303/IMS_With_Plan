using System.Security.Claims;
using IMS.Core.Constants;
using IMS.Core.Domain.Security;
using IMS.Core.Domain.Users;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using IMS.Service.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Tests;

public class PermissionServiceTests
{
    [Fact]
    public async Task AuthorizeAsync_ReflectsRolePermissions()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        var user = await CreateUserAsync(services, "buyer");
        var role = await CreateRoleAsync(services, "Buyer", PermissionNames.PurchaseView,
            PermissionNames.PurchaseCreate);
        await services.GetRequiredService<UserManager<User>>().AddToRoleAsync(user, "Buyer");

        var permissionService = services.GetRequiredService<IPermissionService>();

        Assert.True(await permissionService.AuthorizeAsync(user.Id, PermissionNames.PurchaseView));
        Assert.True(await permissionService.AuthorizeAsync(user.Id, PermissionNames.PurchaseCreate));
        Assert.False(await permissionService.AuthorizeAsync(user.Id, PermissionNames.PurchaseApprove));
        Assert.False(await permissionService.AuthorizeAsync(user.Id, string.Empty));
        Assert.NotNull(role);
    }

    [Fact]
    public async Task AuthorizeAsync_UsesCache_UntilInvalidated()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        var user = await CreateUserAsync(services, "cashier");
        await CreateRoleAsync(services, "Cashier");
        await services.GetRequiredService<UserManager<User>>().AddToRoleAsync(user, "Cashier");

        var roleManager = services.GetRequiredService<RoleManager<Role>>();
        var permissionService = services.GetRequiredService<IPermissionService>();

        Assert.False(await permissionService.AuthorizeAsync(user.Id, PermissionNames.PaymentsManage));

        var role = await roleManager.FindByNameAsync("Cashier");
        await roleManager.AddClaimAsync(role!, new Claim(ImsClaimTypes.Permission, PermissionNames.PaymentsManage));

        // The permission set is cached for the request window.
        Assert.False(await permissionService.AuthorizeAsync(user.Id, PermissionNames.PaymentsManage));

        permissionService.InvalidateCache();
        Assert.True(await permissionService.AuthorizeAsync(user.Id, PermissionNames.PaymentsManage));
    }

    [Fact]
    public async Task UpdateRolePermissionsAsync_AlwaysKeepsAdministrativePermissionsForAdmin()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        var role = await CreateRoleAsync(services, DefaultRoles.Admin);
        var permissionService = services.GetRequiredService<IPermissionService>();

        await permissionService.UpdateRolePermissionsAsync(role.Id, new[] { PermissionNames.DashboardView });

        var granted = await permissionService.GetRolePermissionsAsync(role.Id);

        Assert.Contains(PermissionNames.DashboardView, granted);
        Assert.Contains(PermissionNames.UsersManage, granted);
        Assert.Contains(PermissionNames.RolesManage, granted);
    }

    [Fact]
    public async Task UpdateRolePermissionsAsync_RejectsUnknownPermissions()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        var role = await CreateRoleAsync(services, "Custom");
        var permissionService = services.GetRequiredService<IPermissionService>();

        await Assert.ThrowsAsync<BusinessException>(() =>
            permissionService.UpdateRolePermissionsAsync(role.Id, new[] { "Not.A.Permission" }));
    }

    [Fact]
    public async Task GetGroupsAsync_OrdersModulesByCatalog()
    {
        using var provider = TestServices.Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        await SeedPermissionsAsync(services);

        var permissionService = services.GetRequiredService<IPermissionService>();
        var groups = await permissionService.GetGroupsAsync();

        Assert.Equal(PermissionNames.Modules.Count, groups.Count);
        Assert.Equal("Dashboard", groups[0].Module);
        Assert.All(groups, group => Assert.NotEmpty(group.Permissions));
    }

    private static async Task<User> CreateUserAsync(IServiceProvider services, string userName)
    {
        var userManager = services.GetRequiredService<UserManager<User>>();
        var user = new User { UserName = userName, Email = userName + "@example.test" };
        var result = await userManager.CreateAsync(user, "Password@123");
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    }

    private static async Task<Role> CreateRoleAsync(IServiceProvider services, string name, params string[] permissions)
    {
        var roleManager = services.GetRequiredService<RoleManager<Role>>();
        var role = new Role { Name = name };
        var result = await roleManager.CreateAsync(role);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(e => e.Description)));

        foreach (var permission in permissions)
        {
            await roleManager.AddClaimAsync(role, new Claim(ImsClaimTypes.Permission, permission));
        }

        return role;
    }

    private static async Task SeedPermissionsAsync(IServiceProvider services)
    {
        var dbContext = services.GetRequiredService<AppDbContext>();

        foreach (var definition in PermissionNames.All)
        {
            dbContext.Permissions.Add(new Permission
            {
                Name = definition.Name,
                DisplayName = definition.DisplayName,
                Module = definition.Module,
                SortOrder = definition.SortOrder
            });
        }

        await dbContext.SaveChangesAsync();
    }
}
