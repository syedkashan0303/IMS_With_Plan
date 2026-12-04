using IMS.Core.Domain.Users;
using IMS.Core.Interfaces;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Tests;

/// <summary>
/// Builds a service provider backed by an isolated EF Core InMemory database.
/// The database name can be shared between scopes to simulate separate requests.
/// </summary>
internal static class TestServices
{
    public const string AdminEmail = "admin@buttoncompany.test";
    public const string AdminUserName = "admin";
    public const string AdminPassword = "Admin@12345";

    public static ServiceProvider Build(string? databaseName = null)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddMemoryCache();
        services.AddSingleton<IWorkContext, NullWorkContext>();

        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString()));

        services
            .AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<Role>()
            .AddEntityFrameworkStores<AppDbContext>();

        services.AddScoped<IPermissionService, PermissionService>();

        services.Configure<SeedAdminOptions>(options =>
        {
            options.Email = AdminEmail;
            options.UserName = AdminUserName;
            options.Password = AdminPassword;
            options.FirstName = "Test";
            options.LastName = "Administrator";
        });

        return services.BuildServiceProvider();
    }
}
