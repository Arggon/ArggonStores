using System.Data.Common;
using System.Threading;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Singleton that starts a single PostgreSQL 16 Testcontainers container for the
/// whole test run. Test classes request an isolated database via
/// <see cref="GetConnectionString"/>, so each test class runs against its own
/// fresh database seeded by the test class itself.
/// </summary>
/// <remarks>
/// The container is labeled <c>arggon.testcontainers=1</c> so CI can remove it
/// with <c>scripts/ci/cleanup-testcontainers.sh</c> even when Ryuk cannot (the
/// self-hosted agent is Docker-outside-of-Docker / bridge-networked). Lifetime is
/// refcounted: callers <see cref="Retain"/> when they start using the container
/// and <see cref="ReleaseAsync"/> when finished (see
/// <see cref="PostgreSqlDatabaseFixture{TTestClass}"/>). The last release runs a
/// bounded dispose. Do not register <c>ProcessExit</c> /
/// <c>AssemblyLoadContext.Unloading</c> hooks — those race coverlet's process-exit
/// flush and zero out Domain/Application hits. The labeled CI <c>always()</c>
/// cleanup remains the safety net for crashed or truncated runs.
/// </remarks>
public static class SharedPostgreSqlContainer
{
    private static readonly object Gate = new();
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(30);
    private static PostgreSqlContainer? _container;
    private static int _retainCount;

    /// <summary>
    /// The single shared PostgreSQL 16 container, started lazily on first use.
    /// </summary>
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
                    .WithLabel("arggon.testcontainers.suite", "api");

                // ADO injects BUILD_BUILDID; local runs leave it unset.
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

    /// <summary>
    /// Returns a connection string pointing at the shared container with an
    /// isolated database name. The database is created and the EF migrations
    /// applied by <c>PosDbContext.Database.MigrateAsync()</c> in the test's
    /// <c>InitializeAsync</c>. Call <see cref="Retain"/> once per fixture/class
    /// that will use the container, and <see cref="ReleaseAsync"/> when done.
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

    /// <summary>
    /// Registers one fixture/class as a user of the shared container. Pair with
    /// exactly one <see cref="ReleaseAsync"/> when that fixture/class finishes.
    /// </summary>
    public static void Retain() => Interlocked.Increment(ref _retainCount);

    /// <summary>
    /// Drops one retain lease. When the last lease is released, stops and removes
    /// the shared container with a bounded timeout so coverlet can still flush on
    /// process exit. Safe if never retained (no-op when count is already zero).
    /// </summary>
    public static async Task ReleaseAsync()
    {
        var remaining = Interlocked.Decrement(ref _retainCount);
        if (remaining > 0)
        {
            return;
        }

        if (remaining < 0)
        {
            Interlocked.Exchange(ref _retainCount, 0);
            return;
        }

        await DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Stops and removes the shared container if it was started. Safe to call
    /// more than once. Bounded so a hung Docker stop cannot block coverlet flush.
    /// CI also removes any leftover via the labeled cleanup step.
    /// </summary>
    public static async Task DisposeAsync()
    {
        PostgreSqlContainer? container;
        lock (Gate)
        {
            container = _container;
            _container = null;
        }

        if (container is null)
        {
            return;
        }

        try
        {
            await container.DisposeAsync().AsTask().WaitAsync(DisposeTimeout).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort: CI always() cleanup removes labeled leftovers.
        }
    }
}
