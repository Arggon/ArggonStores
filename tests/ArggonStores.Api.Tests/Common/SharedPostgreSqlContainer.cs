using System.Data.Common;
using System.Diagnostics;
using System.Threading;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests.Common;

public static class SharedPostgreSqlContainer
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
                    .WithLabel("arggon.testcontainers.suite", "api");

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

    internal static string GetUnpooledConnectionString(string databaseName) =>
        GetUnpooledConnectionString(Container, databaseName);

    internal static string GetUnpooledConnectionString(PostgreSqlContainer container, string databaseName)
    {
        var builder = new DbConnectionStringBuilder
        {
            ConnectionString = container.GetConnectionString(),
            ["Database"] = databaseName,
            ["Pooling"] = "false",
            ["Timeout"] = "30",
        };
        builder.Remove("Maximum Pool Size");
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

        MigratedTemplateDatabase.Invalidate(toDispose);
        await DisposeContainerAsync(toDispose).ConfigureAwait(false);
    }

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

        MigratedTemplateDatabase.Invalidate(container);
        await DisposeContainerAsync(container).ConfigureAwait(false);
    }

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
            Debug.WriteLine($"SharedPostgreSqlContainer dispose: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
