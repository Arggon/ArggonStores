using System.Data.Common;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Singleton that starts a single PostgreSQL 16 Testcontainers container for the
/// whole test run. Test classes request an isolated database via
/// <see cref="GetConnectionString"/>, so each test class runs against its own
/// fresh database seeded by the test class itself.
/// </summary>
public static class SharedPostgreSqlContainer
{
    private static readonly Lazy<PostgreSqlContainer> LazyContainer = new(
        () =>
        {
            var container = new PostgreSqlBuilder("postgres:16").Build();
            container.StartAsync().GetAwaiter().GetResult();
            return container;
        },
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// The single shared PostgreSQL 16 container, started lazily on first use.
    /// </summary>
    public static PostgreSqlContainer Container => LazyContainer.Value;

    /// <summary>
    /// Returns a connection string pointing at the shared container with an
    /// isolated database name. The database is created and the EF migrations
    /// applied by <c>PosDbContext.Database.MigrateAsync()</c> in the test's
    /// <c>InitializeAsync</c>.
    /// </summary>
    public static string GetConnectionString(string databaseName)
    {
        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = Container.GetConnectionString(),
            ["Database"] = databaseName
        };
        return builder.ConnectionString;
    }
}
