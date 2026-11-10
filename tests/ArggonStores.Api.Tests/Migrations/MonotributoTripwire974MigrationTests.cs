using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>#974 monotributo tripwire: Up → Down → Up must recreate MonotributoTripwireAudits cleanly.</summary>
public sealed class MonotributoTripwire974MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<MonotributoTripwire974MigrationTests>>
{
    // Previous tip on origin/dev before this leaf.
    private const string BeforeTripwire = "20261109195131_DropRedundantInvoiceAttemptsInvoiceIdIndex1188";
    private const string Tripwire = "20261109202237_AddMonotributoTripwireAudits974";

    private readonly PostgreSqlDatabaseFixture<MonotributoTripwire974MigrationTests> _fixture;

    public MonotributoTripwire974MigrationTests(
        PostgreSqlDatabaseFixture<MonotributoTripwire974MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Up_Down_Up_RecreatesTripwireAuditTableAndUniqueIndex()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        NpgsqlConnection.ClearAllPools();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
        Assert.True(await TableExistsAsync("MonotributoTripwireAudits"));
        Assert.True(await IndexExistsAsync("UQ_MonotributoTripwireAudits_Day_Track_Level"));
        Assert.True(await HasAppendOnlyTriggerAsync());

        await migrator.MigrateAsync(BeforeTripwire);
        Assert.False(await TableExistsAsync("MonotributoTripwireAudits"));

        await context.Database.MigrateAsync();
        Assert.True(await TableExistsAsync("MonotributoTripwireAudits"));
        Assert.True(await IndexExistsAsync("UQ_MonotributoTripwireAudits_Day_Track_Level"));
        Assert.True(await HasAppendOnlyTriggerAsync());

        var applied = await context.Database.GetAppliedMigrationsAsync();
        Assert.Contains(Tripwire, applied);
    }

    private async Task<bool> TableExistsAsync(string table)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
              SELECT 1 FROM information_schema.tables
              WHERE table_schema = 'public' AND table_name = @t);
            """,
            conn);
        cmd.Parameters.AddWithValue("t", table);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> IndexExistsAsync(string indexName)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = @n);""",
            conn);
        cmd.Parameters.AddWithValue("n", indexName);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> HasAppendOnlyTriggerAsync()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
              SELECT 1 FROM pg_trigger
              WHERE tgname = 'trg_MonotributoTripwireAudits_append_only');
            """,
            conn);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }
}
