using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IMS.Service.Data;

/// <summary>
/// Used by <c>dotnet ef</c> at design time so migrations do not need the web project to start.
/// Set the IMS_CONNECTION environment variable to target another database.
/// </summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("IMS_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=ims;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .Options;

        return new AppDbContext(options, new NullWorkContext());
    }
}
