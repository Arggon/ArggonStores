using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1266 ops resolution migration (<c>20261112002853_AddNeedsReceptorOpsResolution1266</c>,
/// additive column + partial index): <c>Down</c> is refused with Postgres <c>55000</c> once a
/// <c>NotInvoiceable</c> hook (<c>Status = 4</c>) or an audited <c>InvoiceDateOverride</c> exists,
/// because rolling back would erase the audited ops resolution history. With no such rows, Down
/// succeeds and drops the column/index (Up re-adds them).
/// </summary>
[RequiresUnmigratedDatabase]
public sealed class AddNeedsReceptorOpsResolution1266MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<AddNeedsReceptorOpsResolution1266MigrationTests>>
{
    private const string Parent = "20261111233117_DropSubscriptionConstanciaInsertFill1195";
    private const string Ops = "20261112002853_AddNeedsReceptorOpsResolution1266";
    private const string Index = "IX_SubscriptionInvoiceHooks_NeedsReceptor";

    private static readonly DateTime Now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<AddNeedsReceptorOpsResolution1266MigrationTests> _fixture;

    public AddNeedsReceptorOpsResolution1266MigrationTests(
        PostgreSqlDatabaseFixture<AddNeedsReceptorOpsResolution1266MigrationTests> fixture) => _fixture = fixture;

    [Fact]
    public async Task Down_WhenNotInvoiceableHookExists_Raises55000_AndKeepsSchema()
    {
        await MigrateToOpsAsync();
        var storeId = await SeedStoreSubscriptionAndHookAsync(
            "ops-mig-1266-closed", status: 4, invoiceDateOverride: null);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => MigrateAsync(Parent));
        Assert.Equal("55000", FindPostgresException(ex)!.SqlState);
        // Nothing dropped; the audited status-4 row is still there.
        Assert.True(await ColumnExistsAsync("SubscriptionInvoiceHooks", "InvoiceDateOverride"));
        Assert.True(await IndexExistsAsync(Index));
        Assert.Equal(1, await ScalarAsync<int>(
            """SELECT COUNT(*)::int FROM "SubscriptionInvoiceHooks" WHERE "StoreId" = $1 AND "Status" = 4""",
            storeId));
    }

    [Fact]
    public async Task Down_WhenAuditedInvoiceDateOverrideExists_Raises55000_AndKeepsSchema()
    {
        await MigrateToOpsAsync();
        await SeedStoreSubscriptionAndHookAsync(
            "ops-mig-1266-override", status: 3, invoiceDateOverride: new DateOnly(2026, 11, 5));

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => MigrateAsync(Parent));
        Assert.Equal("55000", FindPostgresException(ex)!.SqlState);
        Assert.True(await ColumnExistsAsync("SubscriptionInvoiceHooks", "InvoiceDateOverride"));
        Assert.True(await IndexExistsAsync(Index));
    }

    [Fact]
    public async Task Down_WhenOnlyStatus3WithNullOverride_IsAllowed_AndUpRestoresSchema()
    {
        await MigrateToOpsAsync();
        await SeedStoreSubscriptionAndHookAsync(
            "ops-mig-1266-plain", status: 3, invoiceDateOverride: null);

        await MigrateAsync(Parent);

        Assert.False(await ColumnExistsAsync("SubscriptionInvoiceHooks", "InvoiceDateOverride"));
        Assert.False(await IndexExistsAsync(Index));

        await MigrateAsync(Ops);

        Assert.True(await ColumnExistsAsync("SubscriptionInvoiceHooks", "InvoiceDateOverride"));
        Assert.True(await IndexExistsAsync(Index));
        Assert.Equal(1, await ScalarAsync<int>(
            """SELECT COUNT(*)::int FROM "SubscriptionInvoiceHooks" WHERE "Status" = 3"""));
    }

    private async Task MigrateToOpsAsync()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.EnsureDeletedAsync();
        await MigrateAsync(Parent);
        await MigrateAsync(Ops);
    }

    private async Task MigrateAsync(string target)
    {
        await using var context = _fixture.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private async Task<Guid> SeedStoreSubscriptionAndHookAsync(
        string slug, int status, DateOnly? invoiceDateOverride)
    {
        var storeId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var hookId = Guid.NewGuid();
        var planId = Guid.Parse("a9730000-0000-4000-8000-0000000000b0");
        var subdomain = slug + "-store";
        var paymentId = slug + "-pay";

        await ExecAsync(
            """
            INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, '1 Ops Mig St', $3, TRUE, $4, $4)
            """,
            storeId, slug, subdomain, Now);
        await ExecAsync(
            """
            INSERT INTO "StoreSubscriptions"
                ("Id", "StoreId", "PlanId", "Status", "ExternalReference",
                 "TrialStartedAt", "TrialEndsAt", "BandDowngradeStreak", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, 0, $4, $5, $6, 0, $5, $5)
            """,
            subscriptionId, storeId, planId, "store:" + storeId, Now, Now.AddMonths(3));
        await ExecAsync(
            """
            INSERT INTO "SubscriptionInvoiceHooks"
                ("Id", "StoreId", "StoreSubscriptionId", "AuthorizedPaymentId",
                 "AmountArs", "Status", "LastErrorCode", "CreatedAt", "UpdatedAt", "InvoiceDateOverride")
            VALUES ($1, $2, $3, $4, 19999.00, $5, 'OUTSIDE_CBTEFCH_WINDOW', $6, $6, $7)
            """,
            hookId, storeId, subscriptionId, paymentId, status, Now, invoiceDateOverride);
        return storeId;
    }

    private async Task<bool> ColumnExistsAsync(string table, string column)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = @t AND column_name = @c)
            """, conn);
        cmd.Parameters.AddWithValue("t", table);
        cmd.Parameters.AddWithValue("c", column);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<bool> IndexExistsAsync(string name)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = @n)""",
            conn);
        cmd.Parameters.AddWithValue("n", name);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<T> ScalarAsync<T>(string sql, params object?[] args)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        // Positional binding: the SQL uses $1..$n, so parameters must be added in order
        // with no name (same as AddStoreReceptorProfile974MigrationTests).
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue(args[i] ?? DBNull.Value);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task ExecAsync(string sql, params object?[] args)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue(args[i] ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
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
