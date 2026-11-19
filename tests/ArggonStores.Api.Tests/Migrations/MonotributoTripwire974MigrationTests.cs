using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>#974 monotributo tripwire: Up → Down → Up must recreate MonotributoTripwireAudits cleanly.</summary>
[RequiresUnmigratedDatabase]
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

    [Fact]
    public async Task Down_WhenRowsExist_Raises55000_AndKeepsTable()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        NpgsqlConnection.ClearAllPools();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
        Assert.True(await TableExistsAsync("MonotributoTripwireAudits"));

        await using (var conn = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO "MonotributoTripwireAudits"
                ("Id","EvaluationDateArt","Track","Level","CapLabel","CapArs","MetricValueArs","Ratio",
                 "WindowFromArt","WindowToArt","IsProjection","IsAnnualized","MonthsOfHistory","CreatedAtUtc")
                VALUES (gen_random_uuid(), DATE '2026-11-09', 'recategorization', 'watch', 'A 2026-08',
                        1, 1, 0.1, DATE '2025-11-10', DATE '2026-11-09', false, false, NULL, now());
                """,
                conn);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(BeforeTripwire));
        var pg = FindPostgresException(ex);
        Assert.NotNull(pg);
        Assert.Equal("55000", pg.SqlState);
        Assert.Contains("MonotributoTripwireAudits rows exist; export and delete MonotributoTripwireAudits rows first, or keep the migration", pg.Message, StringComparison.Ordinal);
        Assert.Contains("docs/runbooks/migrate-before-deploy.md#974-monotributo-tripwire-audit-history", pg.Message, StringComparison.Ordinal);
        Assert.True(await TableExistsAsync("MonotributoTripwireAudits"));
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

    private static PostgresException? FindPostgresException(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is PostgresException pg)
                return pg;
            ex = ex.InnerException;
        }

        return null;
    }
}
