using System.Data.Common;
using System.Diagnostics;
using System.Text;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests.Common;









public static class IsolatedPostgreSqlCluster<TKey>
{
    private static readonly object Gate = new();
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(30);
    private static PostgreSqlContainer? _container;
    private static int _retainCount;

    public static PostgreSqlContainer Container
    {
        get
        {
            lock (Gate)
            {
                if (_container is not null)
                {
                    return _container;
                }

                var builder = new PostgreSqlBuilder("postgres:16")
                    .WithLabel("arggon.testcontainers", "1")
                    .WithLabel("arggon.testcontainers.suite", "api-" + typeof(TKey).Name);
                var buildId = Environment.GetEnvironmentVariable("BUILD_BUILDID");
                if (!string.IsNullOrWhiteSpace(buildId))
                {
                    builder = builder.WithLabel("arggon.ci.build", buildId);
                }

                var container = builder.Build();
                container.StartAsync().GetAwaiter().GetResult();
                _container = container;
                return container;
            }
        }
    }

    public static string GetConnectionString(string databaseName)
    {
        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = Container.GetConnectionString(),
            ["Database"] = databaseName,
            ["Maximum Pool Size"] = "8",
            ["Timeout"] = "15",
        };
        return builder.ConnectionString;
    }

    public static void Retain()
    {
        lock (Gate)
        {
            _retainCount++;
        }
    }

    public static async Task ReleaseAsync()
    {
        PostgreSqlContainer? toDispose = null;
        lock (Gate)
        {
            if (_retainCount <= 0)
            {
                _retainCount = 0;
                return;
            }

            _retainCount--;
            if (_retainCount == 0)
            {
                toDispose = _container;
                _container = null;
            }
        }

        if (toDispose is null)
        {
            return;
        }

        try
        {
            await toDispose.DisposeAsync().AsTask().WaitAsync(DisposeTimeout).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"IsolatedPostgreSqlCluster<{typeof(TKey).Name}> dispose: {ex.GetType().Name}: {ex.Message}");
        }
    }
}


public sealed class IsolatedPostgreSqlClusterLease<TKey> : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        IsolatedPostgreSqlCluster<TKey>.Retain();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => IsolatedPostgreSqlCluster<TKey>.ReleaseAsync();
}





public sealed class IsolatedPostgreSqlDatabaseFixture<TTestClass> : IAsyncLifetime
{
    private string? _connectionString;
    private string? _databaseName;

    public string ConnectionString =>
        _connectionString ?? throw new InvalidOperationException($"{nameof(IsolatedPostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    public string DatabaseName =>
        _databaseName ?? throw new InvalidOperationException($"{nameof(IsolatedPostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    public async Task InitializeAsync()
    {
        IsolatedPostgreSqlCluster<TTestClass>.Retain();
        try
        {
            var name = new StringBuilder();
            foreach (var c in typeof(TTestClass).Name)
            {
                name.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
            }

            _databaseName = name.ToString()[..Math.Min(40, name.Length)];
            _connectionString = IsolatedPostgreSqlCluster<TTestClass>.GetConnectionString(_databaseName);
            await using var context = CreateContext();
            await context.Database.MigrateAsync();
        }
        catch
        {
            await IsolatedPostgreSqlCluster<TTestClass>.ReleaseAsync();
            throw;
        }
    }

    public Task DisposeAsync() => IsolatedPostgreSqlCluster<TTestClass>.ReleaseAsync();

    public PosDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(_connectionString).Options);
}


public sealed class CheckAppRoleClusterKey;
