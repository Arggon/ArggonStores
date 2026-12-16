using System.Data.Common;
using System.Diagnostics;
using System.Threading;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests.Common;

public static class SharedPostgreSqlContainer
{
    public const string AppRoleEnvironmentVariable = "ARGGON_TEST_API_AS_APP_ROLE";
    public const string AppRoleName = "arggon_app";
    public const string AppLoginRoleName = "arggonstores_app";
    private const string AppLoginPassword = "arggonstores_app_test_password";

    private static readonly object Gate = new();
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(30);
    private static PostgreSqlContainer? _container;
    private static PostgreSqlContainer? _appRoleContainer;
    private static Task? _appRoleEnsureTask;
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

    public static bool IsAppRoleEnabledFromEnvironment()
    {
        var value = Environment.GetEnvironmentVariable(AppRoleEnvironmentVariable);
        return string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value?.Trim(), "1", StringComparison.Ordinal);
    }

    public static string GetConnectionString(string databaseName) =>
        GetConnectionString(databaseName, useAppRole: false);

    public static string GetConnectionString(string databaseName, bool useAppRole) =>
        useAppRole ? GetAppRoleConnectionString(databaseName) : BuildOwnerConnectionString(databaseName);

    public static string GetAppRoleConnectionString(string databaseName) =>
        ToAppRoleConnectionString(BuildOwnerConnectionString(databaseName));

    public static string ToAppRoleConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Username = AppLoginRoleName,
            Password = AppLoginPassword
        };
        return builder.ConnectionString;
    }

    public static Task EnsureAppRoleLoginAsync(CancellationToken cancellationToken = default) =>
        EnsureAppRoleLoginAsync(Container, cancellationToken);

    internal static Task EnsureAppRoleLoginAsync(PostgreSqlContainer container, CancellationToken cancellationToken = default)
    {
        Task ensureTask;
        lock (Gate)
        {
            if (_appRoleEnsureTask is null
                || !ReferenceEquals(_appRoleContainer, container)
                || _appRoleEnsureTask.IsFaulted
                || _appRoleEnsureTask.IsCanceled)
            {
                _appRoleContainer = container;
                _appRoleEnsureTask = ProvisionAppRoleLoginCoreAsync(container, cancellationToken);
            }

            ensureTask = _appRoleEnsureTask;
        }

        return ensureTask;
    }

    private static string BuildOwnerConnectionString(string databaseName)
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

    private static async Task ProvisionAppRoleLoginCoreAsync(PostgreSqlContainer container, CancellationToken cancellationToken)
    {
        var adminConnectionString = GetUnpooledConnectionString(container, "postgres");
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(
            $"""
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{AppRoleName}') THEN
                    CREATE ROLE {AppRoleName} NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
                END IF;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END
            $$;
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{AppLoginRoleName}') THEN
                    CREATE ROLE {AppLoginRoleName} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '{AppLoginPassword}';
                END IF;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END
            $$;
            DO $$
            BEGIN
                IF NOT pg_has_role('{AppLoginRoleName}', '{AppRoleName}', 'MEMBER') THEN
                    GRANT {AppRoleName} TO {AppLoginRoleName} WITH INHERIT TRUE;
                END IF;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END
            $$;
            """,
            connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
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
                if (ReferenceEquals(_appRoleContainer, toDispose))
                {
                    _appRoleContainer = null;
                    _appRoleEnsureTask = null;
                }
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
            if (ReferenceEquals(_appRoleContainer, container))
            {
                _appRoleContainer = null;
                _appRoleEnsureTask = null;
            }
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
