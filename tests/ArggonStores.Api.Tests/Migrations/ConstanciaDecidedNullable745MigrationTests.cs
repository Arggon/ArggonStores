using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #745 B2 / #1184 flag-on blocker 7: a pending arrepentimiento constancia must store no decision
/// date. The migration makes <c>DecidedAt</c>/<c>EffectiveAt</c> nullable and clears the request-time
/// placeholder only for rows whose refund is still pending, keeping real decisions. Down restores
/// the pre-745 placeholder + NOT NULL shape.
/// </summary>
public sealed class ConstanciaDecidedNullable745MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<ConstanciaDecidedNullable745MigrationTests>>
{
    private const string Before745 = "20261106001620_FreezeSubscriptionChargeRefundAttempts1219";

    private readonly PostgreSqlDatabaseFixture<ConstanciaDecidedNullable745MigrationTests> _fixture;

    public ConstanciaDecidedNullable745MigrationTests(
        PostgreSqlDatabaseFixture<ConstanciaDecidedNullable745MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task PendingPlaceholder_Cleared_DecidedRowsKept_AndDownRestoresNotNull()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();

        // Schema before the nullable migration (DecidedAt/EffectiveAt NOT NULL).
        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Before745);

        var requested = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var subPending = Guid.NewGuid();
        var subDecided = Guid.NewGuid();
        var subBaja = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        var immediateId = Guid.NewGuid();
        var bajaId = Guid.NewGuid();

        // Seed one approved charge per subscription: only subPending still owes a refund.
        // replica mode skips FK checks for the synthetic rows; triggers are UPDATE-only.
        await using (var conn = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await ExecAsync(conn, "SET session_replication_role = replica;");
            try
            {
                await InsertChargeAsync(conn, subPending, refundPending: true);
                await InsertChargeAsync(conn, subDecided, refundPending: false);
                await InsertConstanciaAsync(conn, pendingId, subPending, "Arrepentimiento", "TRAMITE-PENDING", requested);
                await InsertConstanciaAsync(conn, immediateId, subDecided, "Arrepentimiento", "TRAMITE-DECIDED", requested);
                await InsertConstanciaAsync(conn, bajaId, subBaja, "Baja", "TRAMITE-BAJA", requested);
            }
            finally
            {
                await ExecAsync(conn, "SET session_replication_role = origin;");
            }
        }

        // Up to tip: the placeholder row is cleared; genuinely decided rows keep their dates.
        await context.Database.MigrateAsync();

        Assert.True(await IsNullableAsync("DecidedAt"));
        Assert.True(await IsNullableAsync("EffectiveAt"));

        var pending = await GetDecisionAsync(pendingId);
        Assert.Null(pending.DecidedAt);
        Assert.Null(pending.EffectiveAt);

        var immediate = await GetDecisionAsync(immediateId);
        Assert.Equal(requested, immediate.DecidedAt);
        Assert.Equal(requested, immediate.EffectiveAt);

        var baja = await GetDecisionAsync(bajaId);
        Assert.Equal(requested, baja.DecidedAt);
        Assert.Equal(requested, baja.EffectiveAt);

        // Down: restores NOT NULL and fills the previous request-time placeholder.
        await migrator.MigrateAsync(Before745);
        Assert.False(await IsNullableAsync("DecidedAt"));
        Assert.False(await IsNullableAsync("EffectiveAt"));
        var restored = await GetDecisionAsync(pendingId);
        Assert.Equal(requested, restored.DecidedAt);
        Assert.Equal(requested, restored.EffectiveAt);
    }

    private static async Task InsertChargeAsync(NpgsqlConnection conn, Guid subscriptionId, bool refundPending)
    {
        await ExecAsync(conn, $"""
            INSERT INTO "SubscriptionCharges"
                ("Id", "StoreId", "StoreSubscriptionId", "PlanId", "AmountArs", "Currency",
                 "Status", "RefundPending", "NcPending", "CreatedAt", "UpdatedAt")
            VALUES
                ('{Guid.NewGuid()}'::uuid, '{Guid.NewGuid()}'::uuid, '{subscriptionId}'::uuid,
                 '{Guid.NewGuid()}'::uuid, 1000.00, 'ARS', 'Approved', {refundPending.ToString().ToLowerInvariant()},
                 false, now(), now());
            """);
    }

    private static async Task InsertConstanciaAsync(
        NpgsqlConnection conn, Guid id, Guid subscriptionId, string kind, string tramiteId, DateTime requested)
    {
        await ExecAsync(conn, $"""
            INSERT INTO "SubscriptionConstancias"
                ("Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId", "Kind", "TramiteId",
                 "Version", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus", "ContentBody",
                 "TemplateKey", "CreatedAt", "DecidedAt", "EffectiveAt", "RetainUntil", "LegalHold")
            VALUES
                ('{id}'::uuid, '{Guid.NewGuid()}'::uuid, '{subscriptionId}'::uuid, '{Guid.NewGuid()}'::uuid,
                 '{kind}', '{tramiteId}', 1, '{requested:O}'::timestamptz, '{requested.AddHours(72):O}'::timestamptz,
                 'Pendiente', 'Pending', 'cuerpo de prueba', 'legal-art10ter.v1', '{requested:O}'::timestamptz,
                 '{requested:O}'::timestamptz, '{requested:O}'::timestamptz, '2031-11-01', false);
            """);
    }

    private async Task<(DateTime? DecidedAt, DateTime? EffectiveAt)> GetDecisionAsync(Guid id)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT "DecidedAt", "EffectiveAt" FROM "SubscriptionConstancias" WHERE "Id" = @id;""", conn);
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            reader.IsDBNull(0) ? null : reader.GetDateTime(0).ToUniversalTime(),
            reader.IsDBNull(1) ? null : reader.GetDateTime(1).ToUniversalTime());
    }

    private async Task<bool> IsNullableAsync(string column)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT is_nullable
            FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name = 'SubscriptionConstancias'
              AND column_name = @column;
            """, conn);
        cmd.Parameters.AddWithValue("column", column);
        return (string)(await cmd.ExecuteScalarAsync())! == "YES";
    }

    private static async Task ExecAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
