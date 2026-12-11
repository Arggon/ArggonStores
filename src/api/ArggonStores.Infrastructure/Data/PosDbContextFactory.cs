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

    public static DbContextOptions<PosDbContext> CreateOptions(string connectionString) =>
        new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(
                NpgsqlConnectionStrings.DisableGssEncryptionUnlessAsked(connectionString),
                npgsql => npgsql.CommandTimeout(DesignTimeCommandTimeout(connectionString)))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;

    public static int DesignTimeCommandTimeout(string connectionString)
    {
        var raw = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var explicitlySet = raw.Keys.Cast<string>()
            .Any(k => string.Equals(k.Replace(" ", string.Empty), "CommandTimeout", StringComparison.OrdinalIgnoreCase));
        return explicitlySet ? new NpgsqlConnectionStringBuilder(connectionString).CommandTimeout : 0;
    }
}
