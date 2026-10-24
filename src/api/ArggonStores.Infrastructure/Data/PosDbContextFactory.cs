using System.Data.Common;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;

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
    /// Design-time options (dotnet ef / migration bundles). #799 QA P2: by default there is no
    /// command timeout, so a CREATE INDEX CONCURRENTLY that waits for older transactions is not
    /// cancelled at Npgsql's default 30s (which leaves an INVALID index). #826 (c): a
    /// <c>Command Timeout</c> written explicitly in the connection string is honored instead, so
    /// the prod deploy (scripts/deploy/apply-migrations.sh) can bound it. The EF option also
    /// survives <c>--connection</c>, which replaces the connection string after this runs.
    /// </summary>
    public static DbContextOptions<PosDbContext> CreateOptions(string connectionString) =>
        new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.CommandTimeout(DesignTimeCommandTimeout(connectionString)))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;

    /// <summary>
    /// Seconds for the design-time command timeout: the connection string's explicit
    /// <c>Command Timeout</c> when present (0 = none), otherwise 0.
    /// </summary>
    public static int DesignTimeCommandTimeout(string connectionString)
    {
        // NpgsqlConnectionStringBuilder.ContainsKey is true for every known keyword, so detect
        // "explicitly written" on the raw key/value pairs (Command Timeout / CommandTimeout).
        var raw = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var explicitlySet = raw.Keys.Cast<string>()
            .Any(k => string.Equals(k.Replace(" ", string.Empty), "CommandTimeout", StringComparison.OrdinalIgnoreCase));
        return explicitlySet ? new NpgsqlConnectionStringBuilder(connectionString).CommandTimeout : 0;
    }
}
