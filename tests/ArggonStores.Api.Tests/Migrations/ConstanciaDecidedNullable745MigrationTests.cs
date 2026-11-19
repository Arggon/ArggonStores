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
[RequiresUnmigratedDatabase]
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
        var bajaWithPendingId = Guid.NewGuid();
        var decidedV2Id = Guid.NewGuid();

        // Seed one approved charge per subscription: only subPending still owes a refund.
        // replica mode skips FK checks AND user triggers for this synthetic seed (pre-745 columns
        // are still NOT NULL, so the explicit dates are the placeholder being migrated away).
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
                // Independence of the backfill predicates: Baja is never cleared even with a
                // RefundPending charge, and Version=2 is never cleared.
                await InsertConstanciaAsync(conn, bajaWithPendingId, subPending, "Baja", "TRAMITE-BAJA-PENDING", requested);
                await InsertConstanciaAsync(conn, decidedV2Id, subPending, "Arrepentimiento", "TRAMITE-V2", requested, version: 2);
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

        // #1195: at tip the temporary INSERT fill has been dropped (forward-only post-rollout
        // contract), so there is no trigger/function left to re-inject a decision date. The
        // pending row keeps the app-supplied NULLs. The Down path below restores the fill in two
        // steps: 20261111233117's Down recreates the current RetainUntil-only body, then
        // 20261106004816's Down restores the pre-745 three-column body (the probe below runs only
        // after both, so it exercises the latter, not 20261111233117's Down).
        var fillArtifacts = await FillArtifactCountAsync();
        Assert.Equal(0L, fillArtifacts.Trigger);
        Assert.Equal(0L, fillArtifacts.Function);

        // The freeze trigger must be re-enabled by the backfill.
        Assert.Equal("O", await TriggerEnabledAsync("trg_subscription_constancia_retention_freeze"));

        var pending = await GetDecisionAsync(pendingId);
        Assert.Null(pending.DecidedAt);
        Assert.Null(pending.EffectiveAt);

        var immediate = await GetDecisionAsync(immediateId);
        Assert.Equal(requested, immediate.DecidedAt);
        Assert.Equal(requested, immediate.EffectiveAt);

        var baja = await GetDecisionAsync(bajaId);
        Assert.Equal(requested, baja.DecidedAt);
        Assert.Equal(requested, baja.EffectiveAt);

        var bajaWithPending = await GetDecisionAsync(bajaWithPendingId);
        Assert.Equal(requested, bajaWithPending.DecidedAt);
        Assert.Equal(requested, bajaWithPending.EffectiveAt);

        var decidedV2 = await GetDecisionAsync(decidedV2Id);
        Assert.Equal(requested, decidedV2.DecidedAt);
        Assert.Equal(requested, decidedV2.EffectiveAt);

        // Down: restores NOT NULL and fills the previous request-time placeholder.
        await migrator.MigrateAsync(Before745);
        Assert.False(await IsNullableAsync("DecidedAt"));
        Assert.False(await IsNullableAsync("EffectiveAt"));
        var restored = await GetDecisionAsync(pendingId);
        Assert.Equal(requested, restored.DecidedAt);
        Assert.Equal(requested, restored.EffectiveAt);

        // Down restores the pre-745 fill so old inserts keep the NOT NULL contract, and must not
        // leave a DEFAULT (year 1) on the columns.
        var afterDown = await ProbeInsertFillAsync(expectedLeap: false);
        Assert.Equal(requested, afterDown.DecidedAt);
        Assert.Equal(requested, afterDown.EffectiveAt);
        Assert.Null(await ColumnDefaultAsync("DecidedAt"));
        Assert.Null(await ColumnDefaultAsync("EffectiveAt"));
    }

    private async Task<(DateTime? DecidedAt, DateTime? EffectiveAt, DateTime? RetainUntil)> ProbeInsertFillAsync(
        bool expectedLeap = true)
    {
        _ = expectedLeap;
        var requested = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await ExecAsync(conn, """
            CREATE TEMP TABLE constancia_fill_probe
                (LIKE public."SubscriptionConstancias" INCLUDING DEFAULTS);
            CREATE TRIGGER constancia_fill_probe_insert
                BEFORE INSERT ON constancia_fill_probe
                FOR EACH ROW
                EXECUTE FUNCTION public.subscription_constancia_retention_insert_fill();
            """);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO constancia_fill_probe
                ("Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId", "Kind", "TramiteId",
                 "Version", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus", "ContentBody",
                 "TemplateKey", "CreatedAt")
            VALUES
                (@id, @store, @sub, @cancel, 'Arrepentimiento', 'PROBE-1', 1,
                 @requested, @due, 'Pendiente', 'Pending', 'cuerpo', 'legal-art10ter.v1', @requested)
            RETURNING "DecidedAt", "EffectiveAt", "RetainUntil";
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("store", Guid.NewGuid());
        cmd.Parameters.AddWithValue("sub", Guid.NewGuid());
        cmd.Parameters.AddWithValue("cancel", Guid.NewGuid());
        cmd.Parameters.AddWithValue("requested", requested);
        cmd.Parameters.AddWithValue("due", requested.AddHours(72));
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            reader.IsDBNull(0) ? null : reader.GetDateTime(0).ToUniversalTime(),
            reader.IsDBNull(1) ? null : reader.GetDateTime(1).ToUniversalTime(),
            reader.IsDBNull(2) ? null : reader.GetDateTime(2));
    }

    private async Task<string?> TriggerEnabledAsync(string triggerName)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT tgenabled FROM pg_trigger
            WHERE tgname = @name AND tgrelid = 'public."SubscriptionConstancias"'::regclass;
            """, conn);
        cmd.Parameters.AddWithValue("name", triggerName);
        return (char)(await cmd.ExecuteScalarAsync())! switch
        {
            'O' => "O",
            'D' => "D",
            'R' => "R",
            'A' => "A",
            _ => "?",
        };
    }

    private async Task<string?> ColumnDefaultAsync(string column)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT column_default FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'SubscriptionConstancias'
              AND column_name = @column;
            """, conn);
        cmd.Parameters.AddWithValue("column", column);
        var result = await cmd.ExecuteScalarAsync();
        return result as string;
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
        NpgsqlConnection conn, Guid id, Guid subscriptionId, string kind, string tramiteId,
        DateTime requested, int version = 1)
    {
        await ExecAsync(conn, $"""
            INSERT INTO "SubscriptionConstancias"
                ("Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId", "Kind", "TramiteId",
                 "Version", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus", "ContentBody",
                 "TemplateKey", "CreatedAt", "DecidedAt", "EffectiveAt", "RetainUntil", "LegalHold")
            VALUES
                ('{id}'::uuid, '{Guid.NewGuid()}'::uuid, '{subscriptionId}'::uuid, '{Guid.NewGuid()}'::uuid,
                 '{kind}', '{tramiteId}', {version}, '{requested:O}'::timestamptz, '{requested.AddHours(72):O}'::timestamptz,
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

    private async Task<(long Trigger, long Function)> FillArtifactCountAsync()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT
                (SELECT COUNT(*) FROM pg_trigger
                 WHERE NOT tgisinternal
                   AND tgname = 'trg_subscription_constancia_retention_insert_fill'),
                (SELECT COUNT(*) FROM pg_proc
                 WHERE pronamespace = 'public'::regnamespace
                   AND proname = 'subscription_constancia_retention_insert_fill');
            """, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetInt64(0), reader.GetInt64(1));
    }

    private static async Task ExecAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
