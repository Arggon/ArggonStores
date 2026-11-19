using System.Data.Common;
using System.Diagnostics;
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
/// <para>
/// Retain count and <c>_container</c> share <see cref="Gate"/>: a last
/// <see cref="ReleaseAsync"/> re-checks the count under the lock before detaching,
/// so a concurrent <see cref="Retain"/> cannot observe a container that is about
/// to be disposed. After detach, the next <see cref="Container"/> access starts a
/// fresh instance.
/// </para>
/// </remarks>
public static class SharedPostgreSqlContainer
{
    private static readonly object Gate = new();
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(30);
    private static PostgreSqlContainer? _container;
    private static int _retainCount;

    /// <summary>
    /// The single shared PostgreSQL 16 container, started lazily on first use.
    /// After a last-release detach, a subsequent access builds a fresh container.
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
            ["Database"] = databaseName,
            // Parallel class fixtures each open an Npgsql pool against one container.
            // Cap per-database pools so a hung/failing reset cannot exhaust max_connections
            // (CI 53300 "too many clients" was observed as a knock-on of #1003b TRUNCATE fails).
            ["Maximum Pool Size"] = "8",
            ["Timeout"] = "15",
        };
        return builder.ConnectionString;
    }

    /// <summary>
    /// Connection string for the template-database plumbing: no connection pooling (the
    /// migrated template must have zero sessions while it is cloned) and a generous
    /// command timeout (the one-time migration of the template can take a few seconds).
    /// </summary>
    internal static string GetUnpooledConnectionString(string databaseName)
    {
        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = Container.GetConnectionString(),
            ["Database"] = databaseName,
            ["Pooling"] = "false",
            ["Timeout"] = "30",
        };
        // Maximum Pool Size is meaningless with Pooling=false; keep the string minimal.
        builder.Remove("Maximum Pool Size");
        return builder.ConnectionString;
    }

    /// <summary>
    /// Registers one fixture/class as a user of the shared container. Pair with
    /// exactly one <see cref="ReleaseAsync"/> when that fixture/class finishes.
    /// Count updates run under <see cref="Gate"/> so they serialize with detach.
    /// </summary>
    public static void Retain()
    {
        lock (Gate)
        {
            _retainCount++;
        }
    }

    /// <summary>
    /// Drops one retain lease. When the last lease is released, detaches the
    /// shared container under <see cref="Gate"/> (only if the count is still 0)
    /// and stops it with a bounded timeout outside the lock so coverlet can still
    /// flush on process exit. A concurrent <see cref="Retain"/> after detach gets
    /// a fresh container on next access. Safe if never retained (no-op when count
    /// is already zero).
    /// </summary>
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

        await DisposeContainerAsync(toDispose).ConfigureAwait(false);
    }

    /// <summary>
    /// Stops and removes the shared container if it was started and no retainers
    /// remain. Safe to call more than once. Bounded so a hung Docker stop cannot
    /// block coverlet flush. CI also removes any leftover via the labeled cleanup
    /// step. Re-checks the retain count under <see cref="Gate"/> before detaching
    /// so a concurrent <see cref="Retain"/> is not left holding a disposed instance.
    /// </summary>
    public static async Task DisposeAsync()
    {
        PostgreSqlContainer? container;
        lock (Gate)
        {
            if (_retainCount != 0)
            {
                return;
            }

            container = _container;
            _container = null;
        }

        if (container is null)
        {
            return;
        }

        await DisposeContainerAsync(container).ConfigureAwait(false);
    }

    /// <summary>
    /// Current retain count. Exposed for concurrency tests of the Gate protocol.
    /// </summary>
    internal static int RetainCount
    {
        get
        {
            lock (Gate)
            {
                return _retainCount;
            }
        }
    }

    private static async Task DisposeContainerAsync(PostgreSqlContainer container)
    {
        try
        {
            await container.DisposeAsync().AsTask().WaitAsync(DisposeTimeout).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Best-effort: CI always() cleanup removes labeled leftovers.
            Debug.WriteLine($"SharedPostgreSqlContainer dispose: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
