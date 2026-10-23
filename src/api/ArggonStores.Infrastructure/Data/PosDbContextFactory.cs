using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Infrastructure.Data;

public class PosDbContextFactory : IDesignTimeDbContextFactory<PosDbContext>
{
    public PosDbContext CreateDbContext(string[] args)
    {
        // Build configuration to read from appsettings.json and environment variables
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string is not configured. " +
                "Set 'ConnectionStrings:DefaultConnection' in appsettings.json or " +
                "environment variables (e.g., POSTGRES_CONNECTION_STRING, POSTGRES_HOST, etc.)");
        }

        return new PosDbContext(CreateOptions(connectionString));
    }

    /// <summary>
    /// Design-time options (dotnet ef / migration bundles). #799 QA P2: no command timeout, so a
    /// CREATE INDEX CONCURRENTLY that waits for older transactions is not cancelled at Npgsql's
    /// default 30s (which leaves an INVALID index). The EF option also survives `--connection`,
    /// which replaces the connection string and any `Command Timeout` in it.
    /// </summary>
    public static DbContextOptions<PosDbContext> CreateOptions(string connectionString) =>
        new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.CommandTimeout(0))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
}
