using System.Diagnostics;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ArggonStores.Tests.Common;

internal static class MigratedTemplateDatabase
{
    internal const string DatabaseName = "arggon_tests_template";

    private static readonly object Gate = new();
    private static PostgreSqlContainer? _container;
    private static Task<string?>? _ensureTask;

    internal static Task<string?> TryEnsureAsync()
    {
        var container = SharedPostgreSqlContainer.Container;
        lock (Gate)
        {
            if (_ensureTask is null
                || !ReferenceEquals(_container, container)
                || (_ensureTask.IsCompleted && (!_ensureTask.IsCompletedSuccessfully || _ensureTask.Result is null)))
            {
                _container = container;
                _ensureTask = CreateAsync(container);
            }

            return _ensureTask;
        }
    }

    internal static void Invalidate(PostgreSqlContainer container)
    {
        lock (Gate)
        {
            if (ReferenceEquals(_container, container))
            {
                _container = null;
                _ensureTask = null;
            }
        }
    }

    internal static async Task<bool> TryCloneAsync(string databaseName)
    {
        try
        {
            await using var connection = new NpgsqlConnection(
                SharedPostgreSqlContainer.GetUnpooledConnectionString("postgres"));
            await connection.OpenAsync().ConfigureAwait(false);
            await using var command = new NpgsqlCommand(
                $"CREATE DATABASE \"{databaseName}\" TEMPLATE \"{DatabaseName}\";",
                connection);
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"MigratedTemplateDatabase clone: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static async Task<string?> CreateAsync(PostgreSqlContainer container)
    {
        try
        {
            var adminConnectionString = SharedPostgreSqlContainer.GetUnpooledConnectionString(container, "postgres");
            await using (var connection = new NpgsqlConnection(adminConnectionString))
            {
                await connection.OpenAsync().ConfigureAwait(false);
                await using (var dropCommand = new NpgsqlCommand(
                    $"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE);",
                    connection))
                {
                    await dropCommand.ExecuteNonQueryAsync().ConfigureAwait(false);
                }

                await using var command = new NpgsqlCommand(
                    $"CREATE DATABASE \"{DatabaseName}\";",
                    connection);
                await command.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            var options = new DbContextOptionsBuilder<PosDbContext>()
                .UseNpgsql(SharedPostgreSqlContainer.GetUnpooledConnectionString(container, DatabaseName))
                .Options;
            await SharedPostgreSqlContainer.EnsureAppRoleLoginAsync(container).ConfigureAwait(false);
            await using (var context = new PosDbContext(options))
            {
                await context.Database.MigrateAsync().ConfigureAwait(false);
            }

            return DatabaseName;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"MigratedTemplateDatabase create: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
