using System.Data.Common;
using System.Runtime.Loader;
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
/// self-hosted agent is Docker-outside-of-Docker / bridge-networked). Callers
/// never need to dispose the shared container themselves; a process-exit hook
/// and <see cref="DisposeAsync"/> stop it on a clean exit.
/// </remarks>
public static class SharedPostgreSqlContainer
{
    private static readonly object Gate = new();
    private static PostgreSqlContainer? _container;
    private static bool _hooksRegistered;

    /// <summary>
    /// The single shared PostgreSQL 16 container, started lazily on first use.
    /// </summary>
    public static PostgreSqlContainer Container
    {
        get
        {
            EnsureHooks();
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

    /// <summary>
    /// Stops and removes the shared container if it was started. Safe to call
    /// more than once. CI also removes any leftover via the labeled cleanup step.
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

        await container.DisposeAsync().ConfigureAwait(false);
    }

    private static void EnsureHooks()
    {
        if (_hooksRegistered)
        {
            return;
        }

        lock (Gate)
        {
            if (_hooksRegistered)
            {
                return;
            }

            AppDomain.CurrentDomain.ProcessExit += (_, _) => TryStopSync();
            AssemblyLoadContext.Default.Unloading += _ => TryStopSync();
            _hooksRegistered = true;
        }
    }

    private static void TryStopSync()
    {
        try
        {
            DisposeAsync().GetAwaiter().GetResult();
        }
        catch
        {
            // Best-effort: CI always() cleanup removes labeled leftovers.
        }
    }
}
