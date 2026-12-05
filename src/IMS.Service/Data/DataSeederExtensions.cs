using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IMS.Service.Data;

public static class DataSeederExtensions
{
    /// <summary>
    /// Applies pending migrations (when using a relational provider) and seeds the database.
    /// </summary>
    public static async Task ApplyMigrationsAndSeedAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;

        var dbContext = provider.GetRequiredService<AppDbContext>();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("IMS.Startup");

        if (dbContext.Database.IsRelational())
        {
            logger.LogInformation("Applying database migrations...");
            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        logger.LogInformation("Seeding permissions, roles, settings and the administrator account...");
        var seeder = provider.GetRequiredService<DataSeeder>();
        await seeder.SeedAsync(cancellationToken);

        var configuration = provider.GetRequiredService<IConfiguration>();

        if (configuration.GetValue("Database:SeedDemoData", false))
        {
            logger.LogInformation("Seeding demo master data (warehouses, items, parties and users)...");
            var demoSeeder = provider.GetRequiredService<DemoDataSeeder>();
            await demoSeeder.SeedAsync(cancellationToken);
        }

        logger.LogInformation("Database seeding finished.");
    }
}
