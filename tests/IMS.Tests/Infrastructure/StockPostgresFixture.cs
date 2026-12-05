using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Tests.Infrastructure;

/// <summary>
/// Dedicated local PostgreSQL database for stock integration tests. It is dropped and recreated
/// (with all migrations) once per test run, so tests exercise the real provider, transactions,
/// indexes and concurrency behaviour. The developer database <c>IMSDB</c> is never touched.
/// Override the target with the <c>IMS_TEST_CONNECTION</c> environment variable if needed.
/// </summary>
public sealed class StockPostgresFixture
{
    public static string ConnectionString { get; } =
        Environment.GetEnvironmentVariable("IMS_TEST_CONNECTION")
        ?? "Host=127.0.0.1;Port=5432;Database=IMSDB_Tests;Username=postgres;Password=sa";

    public StockPostgresFixture()
    {
        using var context = CreateContext();
        context.Database.EnsureDeleted();
        context.Database.Migrate();
    }

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .Options;

        return new AppDbContext(options, new NullWorkContext());
    }
}

[CollectionDefinition(Name)]
public sealed class StockPostgresCollection : ICollectionFixture<StockPostgresFixture>
{
    public const string Name = "stock-postgres";
}
