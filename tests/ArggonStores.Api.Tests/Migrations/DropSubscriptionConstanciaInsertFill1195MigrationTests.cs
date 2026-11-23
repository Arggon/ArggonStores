using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;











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


        Assert.Equal(0L, await ScalarAsync<long>(connection, $"""
            SELECT count(*) FROM "SubscriptionConstancias" WHERE "Id" = '{id:D}'
            """));
    }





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

            var created = DateTime.Parse("2026-11-04T02:30:00Z").ToUniversalTime();
            var expectedRetainUntil = SubscriptionConstancia.ComputeDefaultRetainUntil(created);

            await InsertAppShapedAsync(connection, id, cancellationRequestId, retainUntil: null, created: created);

            var row = await GetFillProbeAsync(connection, id);
            Assert.Equal(expectedRetainUntil, row.RetainUntil);
            Assert.True(row.DecidedAtIsNull);
            Assert.True(row.EffectiveAtIsNull);
            Assert.False(row.LegalHold);
        }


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



    [Fact]
    public async Task Rerun_Up_IsIdempotent_WithAndWithoutTheFillPresent()
    {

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
