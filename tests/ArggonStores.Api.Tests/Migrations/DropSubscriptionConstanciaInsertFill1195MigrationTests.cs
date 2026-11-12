using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1195 follow-up (<c>task-1199-drop-constancia-insert-fill</c>): <c>DropSubscriptionConstanciaInsertFill1195</c>
/// is the forward-only removal of the temporary INSERT fill kept by #1181 for the rolling deploy.
/// It must sort after the prior dev tip (<c>20261111220000</c>) and the release head, drop the
/// trigger and function idempotently, leave the retention contract (guard triggers, NOT NULL,
/// LegalHold) untouched, fail closed with 23502 on an INSERT without <c>RetainUntil</c>, and its
/// <b>isolated</b> Down must recreate the RetainUntil-only body from <c>20261106004816</c>
/// (never the #1181 three-column body) so a probe insert omitting <c>RetainUntil</c> is filled
/// again and decision dates stay NULL.
/// </summary>
public class DropSubscriptionConstanciaInsertFill1195MigrationTests : IAsyncLifetime
{
    private const string DatabaseName = "drop_subscription_constancia_insert_fill_1195_tests";
    private const string DropMigrationSuffix = "DropSubscriptionConstanciaInsertFill1195";
    private const string DropMigrationId = "20261111233117_" + DropMigrationSuffix;
    private const string PriorTipMigration = "20261111220000_DropPaymentTransactionStoreIdFillTrigger1036";
    private const string PriorTipMigrationSuffix = "DropPaymentTransactionStoreIdFillTrigger1036";
    private const string ReleaseHeadMigration = "20261110140000_RevokeNonAppDefinerExecute1291";
    private const string ReleaseHeadMigrationSuffix = "RevokeNonAppDefinerExecute1291";
    private const string FunctionName = "subscription_constancia_retention_insert_fill";
    private const string TriggerName = "trg_subscription_constancia_retention_insert_fill";

    private readonly Guid _storeId = Guid.Parse("1195d000-0000-4000-8000-000000000001");
    private Guid _subscriptionId;
    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        try
        {
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);
            await using (var context = CreateContext())
            {
                await context.Database.EnsureDeletedAsync();
                await context.Database.MigrateAsync();
            }

            await EnsurePlanAsync();
            await SeedStoreAndSubscriptionAsync();
        }
        catch
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            NpgsqlConnection.ClearAllPools();
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        finally
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
        }
    }

    // Ordering contract: the drop must sort strictly after the prior dev tip (20261111220000,
    // #1036 drop) and after the 2026-11-12 release head (20261110140000 / M57). It is NOT pinned
    // as the assembly's last migration: later releases append migrations after it (#1324 d8f5fd55).
    [Fact]
    public void DropMigration_SortsAfterPriorTipAndReleaseHead()
    {
        using var context = CreateContext();
        var ids = context.Database.GetMigrations().ToList();
        var drop = IndexOf(ids, DropMigrationSuffix);
        var priorTip = IndexOf(ids, PriorTipMigrationSuffix);
        var releaseHead = IndexOf(ids, ReleaseHeadMigrationSuffix);

        Assert.Equal(DropMigrationId, ids[drop]);
        Assert.True(priorTip < drop);
        Assert.True(releaseHead < drop);
        Assert.True(string.CompareOrdinal(ids[drop], PriorTipMigration) > 0);
        Assert.True(string.CompareOrdinal(ids[drop], ReleaseHeadMigration) > 0);
    }

    // At the migration tip the fill is gone but the retention contract is untouched: the four
    // guard triggers stay enabled, RetainUntil stays NOT NULL (+ its 5-year CHECK validated),
    // DecidedAt/EffectiveAt stay nullable by design (#1184), and LegalHold keeps NOT NULL/false.
    [Fact]
    public async Task AtTip_FillIsGone_AndRetentionContractIsUntouched()
    {
        await using var connection = await OpenAsync();

        Assert.False(await TriggerExistsAsync(connection));
        Assert.False(await FunctionExistsAsync(connection));

        Assert.Equal(4L, await ScalarAsync<long>(connection, """
            SELECT count(*) FROM pg_trigger
            WHERE NOT tgisinternal AND tgenabled = 'O'
              AND tgname IN (
                  'trg_subscription_constancia_retention_freeze',
                  'trg_subscription_constancia_retention_delete_guard',
                  'trg_subscription_constancia_retention_block_truncate',
                  'trg_subscription_constancia_retention_audit')
            """));

        Assert.True(await ColumnIsNotNullAsync(connection, "RetainUntil"));
        Assert.False(await ColumnIsNotNullAsync(connection, "DecidedAt"));
        Assert.False(await ColumnIsNotNullAsync(connection, "EffectiveAt"));
        Assert.True(await ColumnIsNotNullAsync(connection, "LegalHold"));
        Assert.True(await ColumnHasDefaultAsync(connection, "LegalHold"));

        Assert.True(await ScalarAsync<bool>(connection, """
            SELECT convalidated FROM pg_constraint
            WHERE conrelid = 'public."SubscriptionConstancias"'::regclass
              AND conname = 'CK_SubscriptionConstancias_RetainUntil_GeCreatedArt'
            """));
    }

    // The dev app always supplies RetainUntil; a writer that forgets it now fails closed on the
    // NOT NULL contract instead of being silently filled by the dropped trigger.
    [Fact]
    public async Task AfterDrop_InsertWithoutRetainUntil_FailsNotNull23502()
    {
        await using var connection = await OpenAsync();
        var cancellationRequestId = await SeedCancellationRequestAsync();
        var id = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAppShapedAsync(connection, id, cancellationRequestId, retainUntil: null));
        Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        Assert.Contains("RetainUntil", ex.MessageText);

        // Nothing was silently inserted.
        Assert.Equal(0L, await ScalarAsync<long>(connection, $"""
            SELECT count(*) FROM "SubscriptionConstancias" WHERE "Id" = '{id:D}'
            """));
    }

    // Isolated Down: migrate ONLY to the prior tip (20261111220000) so this migration's own Down
    // runs — 20261106004816's Down (which would restore the three-column body) does NOT run.
    // The recreated function must be the RetainUntil-only body; an INSERT that omits RetainUntil
    // is filled with ART(CreatedAt)+5y while DecidedAt/EffectiveAt stay NULL.
    [Fact]
    public async Task Down_IsIsolated_RestoresRetainUntilOnlyFill()
    {
        await MigrateToAsync(PriorTipMigration);

        await using (var connection = await OpenAsync())
        {
            Assert.True(await TriggerExistsAsync(connection));
            Assert.True(await FunctionExistsAsync(connection));
            Assert.True(await FunctionIsRetainUntilOnlyAsync(connection));

            var cancellationRequestId = await SeedCancellationRequestAsync();
            var id = Guid.NewGuid();
            // 2026-11-04 02:30 UTC = 2026-11-03 23:30 ART → ART date 2026-11-03 + 5y.
            var created = DateTime.Parse("2026-11-04T02:30:00Z").ToUniversalTime();
            var expectedRetainUntil = SubscriptionConstancia.ComputeDefaultRetainUntil(created);

            await InsertAppShapedAsync(connection, id, cancellationRequestId, retainUntil: null, created: created);

            var row = await GetFillProbeAsync(connection, id);
            Assert.Equal(expectedRetainUntil, row.RetainUntil);
            Assert.True(row.DecidedAtIsNull);
            Assert.True(row.EffectiveAtIsNull);
            Assert.False(row.LegalHold);
        }

        // Re-applying Up from the restored state removes the fill again (same migration's Up).
        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await HistoryHasAsync(connection, DropMigrationId));

            var cancellationRequestId = await SeedCancellationRequestAsync();
            var ex = await Assert.ThrowsAsync<PostgresException>(
                () => InsertAppShapedAsync(connection, Guid.NewGuid(), cancellationRequestId, retainUntil: null));
            Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        }
    }

    // Idempotency: the Up must be clean both when the fill is present (after a Down) and when it
    // is already gone. A history row re-run must never fail.
    [Fact]
    public async Task Rerun_Up_IsIdempotent_WithAndWithoutTheFillPresent()
    {
        // Fill present: roll the drop back, then force its Up to run again.
        await MigrateToAsync(PriorTipMigration);
        await using (var connection = await OpenAsync())
        {
            Assert.True(await TriggerExistsAsync(connection));
            Assert.False(await HistoryHasAsync(connection, DropMigrationId));
        }

        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await HistoryHasAsync(connection, DropMigrationId));

            // Fill already absent: forced re-run is a clean no-op.
            await DeleteDropHistoryAsync(connection);
        }

        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await HistoryHasAsync(connection, DropMigrationId));
            Assert.True(await ColumnIsNotNullAsync(connection, "RetainUntil"));
        }
    }

    private async Task EnsurePlanAsync()
    {
        await using var context = CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private async Task SeedStoreAndSubscriptionAsync()
    {
        var now = DateTime.Parse("2026-11-01T15:00:00Z").ToUniversalTime();
        await using var context = CreateContext();
        context.Stores.Add(new Store(
            _storeId, "Drop1199", "Addr", null, null, null, null, null, null, "drop1199-1", now));
        await context.SaveChangesAsync();

        var sub = StoreSubscription.CreateTrial(_storeId, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
        sub.CancelByBaja(now);
        context.StoreSubscriptions.Add(sub);
        await context.SaveChangesAsync();
        _subscriptionId = sub.Id;
    }

    private async Task<Guid> SeedCancellationRequestAsync()
    {
        var now = DateTime.UtcNow;
        await using var context = CreateContext();
        var request = SubscriptionCancellationRequest.Create(
            _storeId,
            _subscriptionId,
            SubscriptionCancelReasons.Baja,
            $"TRAMITE-1199-{Guid.NewGuid():N}",
            now,
            null,
            null,
            null);
        context.SubscriptionCancellationRequests.Add(request);
        await context.SaveChangesAsync();
        return request.Id;
    }

    /// <summary>The app's INSERT shape with an explicit <c>RetainUntil</c>; null omits column.</summary>
    private Task InsertAppShapedAsync(
        NpgsqlConnection connection,
        Guid id,
        Guid cancellationRequestId,
        DateOnly? retainUntil,
        DateTime? created = null)
    {
        var createdAt = created ?? DateTime.UtcNow;
        var retain = retainUntil is null ? string.Empty : ", \"RetainUntil\"";
        var retainValue = retainUntil is null ? string.Empty : $", '{retainUntil.Value:yyyy-MM-dd}'::date";

        return ExecAsync(connection, $"""
            INSERT INTO "SubscriptionConstancias"
                ("Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId", "Kind", "TramiteId",
                 "Version", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus", "ContentBody",
                 "TemplateKey", "CreatedAt"{retain})
            VALUES
                ('{id:D}', '{_storeId:D}', '{_subscriptionId:D}', '{cancellationRequestId:D}', 'Baja',
                 'TRAMITE-1199-{id:N}', 1, '{createdAt:O}'::timestamptz,
                 '{createdAt.AddHours(72):O}'::timestamptz, 'Pendiente', 'Pending',
                 'cuerpo de prueba', 'legal-art10ter.v1', '{createdAt:O}'::timestamptz{retainValue});
            """);
    }

    private static async Task<(DateOnly RetainUntil, bool DecidedAtIsNull, bool EffectiveAtIsNull, bool LegalHold)> GetFillProbeAsync(
        NpgsqlConnection connection, Guid id)
    {
        await using var cmd = new NpgsqlCommand($"""
            SELECT "RetainUntil"::text, "DecidedAt" IS NULL, "EffectiveAt" IS NULL, "LegalHold"
            FROM "SubscriptionConstancias" WHERE "Id" = '{id:D}'
            """, connection);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            DateOnly.Parse(reader.GetString(0), System.Globalization.CultureInfo.InvariantCulture),
            reader.GetBoolean(1),
            reader.GetBoolean(2),
            reader.GetBoolean(3));
    }

    private static Task DeleteDropHistoryAsync(NpgsqlConnection connection) =>
        ExecAsync(connection, $"""
            DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{DropMigrationId}'
            """);

    private async Task MigrateToAsync(string target)
    {
        await using var context = CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private async Task MigrateToHeadAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    private static int IndexOf(List<string> ids, string suffix)
    {
        var idx = ids.FindIndex(id => id.EndsWith("_" + suffix, StringComparison.Ordinal));
        if (idx < 0)
            throw new InvalidOperationException($"Migration ending with {suffix} not found.");
        return idx;
    }

    private PosDbContext CreateContext() =>
        new(PosDbContextFactory.CreateOptions(_connectionString));

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private static Task<bool> HistoryHasAsync(NpgsqlConnection connection, string migrationId) =>
        ScalarAsync<bool>(connection, $"""
            SELECT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{migrationId}')
            """);

    // BEFORE (2) | ROW (1) | INSERT (4) = 7, enabled, no column list (tgattr empty).
    private static Task<bool> TriggerExistsAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"""
            SELECT EXISTS (
                SELECT 1 FROM pg_trigger t
                JOIN pg_class c ON c.oid = t.tgrelid
                JOIN pg_proc p ON p.oid = t.tgfoid
                WHERE t.tgname = '{TriggerName}'
                  AND c.relname = 'SubscriptionConstancias'
                  AND p.proname = '{FunctionName}'
                  AND t.tgenabled = 'O'
                  AND t.tgtype::int = 7
                  AND cardinality(t.tgattr::int2[]) = 0)
            """);

    private static Task<bool> FunctionExistsAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"SELECT to_regprocedure('public.{FunctionName}()') IS NOT NULL");

    // The pre-drop shape is 20261106004816's Up: RetainUntil-only fill, pinned search_path,
    // SECURITY INVOKER (default ACL). It must NOT carry the #1181 three-column body.
    private static Task<bool> FunctionIsRetainUntilOnlyAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"""
            SELECT NOT p.prosecdef
               AND p.proconfig = ARRAY['search_path=pg_catalog, public']
               AND p.prosrc LIKE '%NEW."RetainUntil"%'
               AND p.prosrc NOT LIKE '%NEW."DecidedAt"%'
               AND p.prosrc NOT LIKE '%NEW."EffectiveAt"%'
            FROM pg_proc p WHERE p.oid = 'public.{FunctionName}()'::regprocedure
            """);

    private static Task<bool> ColumnIsNotNullAsync(NpgsqlConnection connection, string column) =>
        ScalarAsync<bool>(connection, $"""
            SELECT a.attnotnull FROM pg_attribute a
            WHERE a.attrelid = 'public."SubscriptionConstancias"'::regclass
              AND a.attname = '{column}' AND NOT a.attisdropped
            """);

    private static Task<bool> ColumnHasDefaultAsync(NpgsqlConnection connection, string column) =>
        ScalarAsync<bool>(connection, $"""
            SELECT EXISTS (
                SELECT 1 FROM pg_attrdef d
                JOIN pg_attribute a ON a.attrelid = d.adrelid AND a.attnum = d.adnum
                WHERE d.adrelid = 'public."SubscriptionConstancias"'::regclass
                  AND a.attname = '{column}')
            """);
}
