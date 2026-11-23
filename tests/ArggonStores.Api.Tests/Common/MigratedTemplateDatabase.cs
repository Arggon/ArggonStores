using System.Diagnostics;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Common;


























internal static class MigratedTemplateDatabase
{
    internal const string DatabaseName = "arggon_tests_template";

    private static readonly object Gate = new();
    private static Task<string?>? _ensureTask;






    internal static Task<string?> TryEnsureAsync()
    {
        lock (Gate)
        {
            return _ensureTask ??= CreateAsync();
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
