using System.Diagnostics;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Common;

/// <summary>
/// One fully migrated PostgreSQL template database per test run, cloned per test class
/// by <see cref="PostgreSqlDatabaseFixture{TTestClass}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Replaying the EF migrations cost ~2.4 s per class (105 migrations, 53 tables); the suite has
/// ~160 database classes, so per-class migration dominated a large part of the Api.Tests run.
/// Applying them once to this template and cloning it with
/// <c>CREATE DATABASE … TEMPLATE</c> costs ~0.2 s per class.
/// </para>
/// <para>
/// <b>Requirements:</b> the template database must have no active connections while it is
/// cloned, so this class migrates it through a <c>Pooling=false</c> connection and drops it
/// with the same setting. Classes that need an earlier migration opt out with
/// <see cref="RequiresUnmigratedDatabaseAttribute"/>.
/// </para>
/// <para>
/// <b>Fail-safe:</b> if the template cannot be created or cloned (container limitation,
/// leftover database, unexpected migration failure) <see cref="TryEnsureAsync"/> returns
/// <c>null</c> / <see cref="TryCloneAsync"/> returns <c>false</c> and the fixture falls back to
/// the previous per-class <c>MigrateAsync</c> path, so the suite degrades to the old speed
/// instead of failing.
/// </para>
/// </remarks>
internal static class MigratedTemplateDatabase
{
    internal const string DatabaseName = "arggon_tests_template";

    private static readonly object Gate = new();
    private static Task<string?>? _ensureTask;

    /// <summary>
    /// Builds and migrates the template once per process. Concurrent callers share the same
    /// task. Returns the template database name, or <c>null</c> when it could not be built
    /// (callers then fall back to per-class migrations).
    /// </summary>
    internal static Task<string?> TryEnsureAsync()
    {
        lock (Gate)
        {
            return _ensureTask ??= CreateAsync();
        }
    }

    /// <summary>
    /// Clones the migrated template into <paramref name="databaseName"/>. Returns
    /// <c>false</c> when PostgreSQL refuses the clone (callers fall back to migrating).
    /// </summary>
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

    private static async Task<string?> CreateAsync()
    {
        try
        {
            var adminConnectionString = SharedPostgreSqlContainer.GetUnpooledConnectionString("postgres");
            await using (var connection = new NpgsqlConnection(adminConnectionString))
            {
                await connection.OpenAsync().ConfigureAwait(false);
                await using var command = new NpgsqlCommand(
                    $"CREATE DATABASE \"{DatabaseName}\";",
                    connection);
                await command.ExecuteNonQueryAsync().ConfigureAwait(false);
            }

            // Pooling=false: no idle Npgsql connections may remain on the template, or the
            // clone fails with "source database is being accessed by other users".
            var options = new DbContextOptionsBuilder<PosDbContext>()
                .UseNpgsql(SharedPostgreSqlContainer.GetUnpooledConnectionString(DatabaseName))
                .Options;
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
