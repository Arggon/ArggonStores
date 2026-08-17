using System.Data.Common;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests;

/// <summary>
/// xUnit collection that shares a single PostgreSQL 16 container across all
/// test classes that require real PostgreSQL behavior (EF.Functions.ILike,
/// relational RemoveRange + re-add, etc.).
/// </summary>
[CollectionDefinition(PostgreSqlContainerFixture.CollectionName)]
public class PostgreSqlContainerCollection : ICollectionFixture<PostgreSqlContainerFixture>
{
}

/// <summary>
/// Starts one PostgreSQL 16 Testcontainers container for the whole collection.
/// Test classes request an isolated database via <see cref="GetConnectionString"/>,
/// so each test runs against a fresh schema seeded by the test class itself.
/// </summary>
public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
    public const string CollectionName = "postgres";

    private PostgreSqlContainer? _container;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:16")
            .Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            _container = null;
        }
    }

    /// <summary>
    /// Returns a connection string pointing at the shared container with an
    /// isolated database name. The database is created and the EF migrations
    /// applied by <c>PosDbContext.Database.MigrateAsync()</c> in the test's
    /// <c>InitializeAsync</c>.
    /// </summary>
    public string GetConnectionString(string databaseName)
    {
        if (_container is null)
            throw new InvalidOperationException("PostgreSQL container has not been started.");

        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = _container.GetConnectionString(),
            ["Database"] = databaseName
        };
        return builder.ConnectionString;
    }
}
