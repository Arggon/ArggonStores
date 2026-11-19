using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #974 follow-up / #1189: the store-GUC guard on the DEFINER attempt purges must be created by the
/// migration and removed by <c>Down</c> (pre-guard functions trust <c>p_store_id</c> alone).
/// </summary>
[RequiresUnmigratedDatabase]
public sealed class AddStoreGucGuardToAttemptPurges1189MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<AddStoreGucGuardToAttemptPurges1189MigrationTests>>
{
    private const string Before1189 = "20261106144526_FreezeChargesAndGuardRefundAttempts1219F";

    private readonly PostgreSqlDatabaseFixture<AddStoreGucGuardToAttemptPurges1189MigrationTests> _fixture;

    public AddStoreGucGuardToAttemptPurges1189MigrationTests(
        PostgreSqlDatabaseFixture<AddStoreGucGuardToAttemptPurges1189MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Up_EnforcesStoreGuc_Down_RestoresUnguardedFunctions()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();
        var storeId = Guid.NewGuid();

        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before1189);

        // Pre-guard: a missing store GUC is accepted (returns 0 rows for a store with none).
        Assert.Equal(0L, await PurgeAsync(storeId));

        await context.Database.MigrateAsync();

        var ex = await Assert.ThrowsAsync<PostgresException>(() => PurgeAsync(storeId));
        Assert.Equal("22023", ex.SqlState);
        Assert.Contains("Store context is required", ex.MessageText, StringComparison.Ordinal);

        await migrator.MigrateAsync(Before1189);
        Assert.Equal(0L, await PurgeAsync(storeId));

        await context.Database.MigrateAsync();
        ex = await Assert.ThrowsAsync<PostgresException>(() => PurgeAsync(storeId));
        Assert.Equal("22023", ex.SqlState);
    }

    [Fact]
    public async Task TransactionLocalGuc_IsHonoured_AndScopedToItsTransaction()
    {
        await using var context = _fixture.CreateContext();
        var storeId = Guid.NewGuid();
        await context.Database.MigrateAsync();

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        // Transaction-local GUC (the production RunAs pattern) is visible inside its transaction...
        await using (var tx = new NpgsqlCommand(
            $"""
            BEGIN;
            SELECT set_config('app.store_id', '{storeId}', true);
            SELECT public.platform_subscription_invoice_attempts_purge_expired('{storeId}'::uuid,
                ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);
            COMMIT;
            """, conn))
        {
            await tx.ExecuteNonQueryAsync();
        }

        // ...and gone after commit, so the next call without RunAs must fail closed.
        var ex = await Assert.ThrowsAsync<PostgresException>(() => PurgeAsync(storeId));
        Assert.Equal("22023", ex.SqlState);
        Assert.Contains("Store context is required", ex.MessageText, StringComparison.Ordinal);
    }

    private async Task<long> PurgeAsync(Guid storeId)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            $"SELECT public.platform_subscription_invoice_attempts_purge_expired('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);",
            conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
