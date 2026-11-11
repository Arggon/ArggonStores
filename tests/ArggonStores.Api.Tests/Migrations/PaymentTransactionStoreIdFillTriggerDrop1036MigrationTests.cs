using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Migrations;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1036 follow-up (<c>task-1036-storeid-fill-trigger-drop</c>, release plan O3):
/// <c>DropPaymentTransactionStoreIdFillTrigger1036</c> is the forward-only removal of the
/// temporary NULL-only fill bridge from <c>20261103180000</c>. It must sort after the release
/// head, drop the trigger and function idempotently, keep the <c>"StoreId"</c> NOT NULL
/// contract and the composite FK to <c>EcommerceOrders</c> intact (so an INSERT without
/// <c>StoreId</c> fails closed with 23502), and its Down must recreate the bridge exactly.
/// </summary>
public class PaymentTransactionStoreIdFillTriggerDrop1036MigrationTests : IAsyncLifetime
{
    private const string DatabaseName = "payment_transaction_storeid_fill_trigger_drop_1036_tests";
    private const string DropMigrationSuffix = "DropPaymentTransactionStoreIdFillTrigger1036";
    private const string DropMigrationId = "20261111220000_" + DropMigrationSuffix;
    private const string FillMigrationSuffix = "AddPaymentTransactionStoreIdFillTrigger1036";
    private const string ReleaseHeadMigration = "20261110140000_RevokeNonAppDefinerExecute1291";
    private const string ReleaseHeadMigrationSuffix = "RevokeNonAppDefinerExecute1291";
    private const string OrderStoreCompositeFk = "FK_PaymentTransactions_EcommerceOrders_Id_StoreId";
    private const string FunctionName = DropPaymentTransactionStoreIdFillTrigger1036.FunctionName;
    private const string TriggerName = DropPaymentTransactionStoreIdFillTrigger1036.TriggerName;

    private static readonly Guid StoreAId = Guid.Parse("1036d000-0000-0000-0000-00000000000a");
    private static readonly Guid StoreBId = Guid.Parse("1036d000-0000-0000-0000-00000000000b");
    private static readonly Guid CategoryId = Guid.Parse("1036d000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("1036d000-0000-0000-0000-000000000003");
    private static readonly Guid OrderAId = Guid.Parse("1036d000-0000-0000-0000-0000000000a1");
    private static readonly Guid OrderBId = Guid.Parse("1036d000-0000-0000-0000-0000000000b1");

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        try
        {
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
            await context.Database.MigrateAsync();
            await SeedAsync();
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

    // Ordering contract: the drop must be the newest migration and sort after the release head
    // (20261110140000 / M57), so the current/finished release's bundle can never apply it.
    [Fact]
    public void DropMigration_IsLast_AndSortsAfterTheReleaseHead()
    {
        using var context = CreateContext();
        var ids = context.Database.GetMigrations().ToList();
        var drop = IndexOf(ids, DropMigrationSuffix);
        var releaseHead = IndexOf(ids, ReleaseHeadMigrationSuffix);

        // Not pinned as the assembly's last migration: later releases append migrations after
        // this one (#1199 is already queued). The drop only has to sort after the release head,
        // which the index/ordinal checks below assert.
        Assert.Equal(DropMigrationId, ids[drop]);
        Assert.True(releaseHead < drop);
        Assert.True(string.CompareOrdinal(ids[drop], ReleaseHeadMigration) > 0);
    }

    // At the migration tip the bridge is gone, but nothing else changed: "StoreId" is still
    // NOT NULL and the composite order-store FK is still there (and validated).
    [Fact]
    public async Task AtTip_BridgeIsGone_ButStoreIdContractAndCompositeFkSurvive()
    {
        await using var connection = await OpenAsync();

        Assert.False(await TriggerExistsAsync(connection));
        Assert.False(await FunctionExistsAsync(connection));
        Assert.Equal(0L, await ScalarAsync<long>(connection, $"""
            SELECT count(*) FROM pg_proc
            WHERE pronamespace = 'public'::regnamespace AND proname = '{FunctionName}'
            """));

        Assert.True(await StoreIdIsNotNullAsync(connection));
        Assert.True(await ConstraintExistsAsync(connection, OrderStoreCompositeFk));
    }

    // The dev app always supplies StoreId; a writer that forgets it now fails closed on the
    // NOT NULL contract instead of being silently filled from the parent order.
    [Fact]
    public async Task AfterDrop_InsertWithoutStoreId_FailsNotNull23502()
    {
        await using var connection = await OpenAsync();

        var id = Guid.NewGuid();
        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertMasterShapedAsync(connection, id, OrderAId));
        Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        Assert.Contains("StoreId", ex.MessageText);
        Assert.Equal(0L, await ScalarAsync<long>(connection, $"""SELECT count(*) FROM "PaymentTransactions" WHERE "Id" = '{id}'"""));

        // An UPDATE that writes NULL fails on the same NOT NULL (no fill trigger left to rescue it).
        var kept = Guid.NewGuid();
        await InsertWithStoreIdAsync(connection, kept, OrderAId, StoreAId);
        var update = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, $"""
            UPDATE "PaymentTransactions" SET "StoreId" = NULL WHERE "Id" = '{kept}'
            """));
        Assert.Equal(PostgresErrorCodes.NotNullViolation, update.SqlState);
    }

    // The composite FK, not the dropped trigger, still judges the denormalized StoreId.
    [Fact]
    public async Task AfterDrop_InsertWithStoreId_Succeeds_AndMismatchFailsCompositeFk()
    {
        await using var connection = await OpenAsync();

        var matching = Guid.NewGuid();
        await InsertWithStoreIdAsync(connection, matching, OrderAId, StoreAId);
        Assert.Equal(StoreAId, await StoreIdOfAsync(connection, matching));

        var mismatched = Guid.NewGuid();
        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertWithStoreIdAsync(connection, mismatched, OrderAId, StoreBId));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
    }

    // Down fidelity: rolling the drop back recreates the bridge exactly as 20261103180000 Up
    // did (same body/attributes/ACL/trigger shape) and an INSERT without StoreId is filled again.
    [Fact]
    public async Task Down_RestoresBridge_AndFillsInsertWithoutStoreIdAgain()
    {
        await MigrateToAsync(ReleaseHeadMigration);

        await using (var connection = await OpenAsync())
        {
            Assert.True(await TriggerExistsAsync(connection));
            Assert.True(await FunctionExistsAsync(connection));
            Assert.True(await FunctionShapeIsPinnedAsync(connection));
            Assert.False(await FunctionIsExecutableByPublicAsync(connection));
            Assert.Equal(0L, await NonOwnerFunctionAclEntriesAsync(connection));
            Assert.True(await StoreIdIsNotNullAsync(connection));

            var a = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, a, OrderAId);
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, a));

            var b = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, b, OrderBId);
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, b));

            // The recreated trigger is NULL-only on UPDATE as well.
            await ExecAsync(connection, $"""UPDATE "PaymentTransactions" SET "StoreId" = NULL WHERE "Id" = '{a}'""");
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, a));
        }

        // Re-applying Up from that restored state removes the bridge again.
        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await HistoryHasAsync(connection, DropMigrationId));

            var ex = await Assert.ThrowsAsync<PostgresException>(
                () => InsertMasterShapedAsync(connection, Guid.NewGuid(), OrderAId));
            Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        }
    }

    // Idempotency: the Up must be clean both when the bridge is present (rolled back) and when
    // it is already gone. A history row re-run must never fail.
    [Fact]
    public async Task Rerun_Up_IsIdempotent_WithAndWithoutTheBridgePresent()
    {
        // Bridge present: roll the drop back, then force its Up to run again.
        await MigrateToAsync(ReleaseHeadMigration);
        await using (var connection = await OpenAsync())
        {
            Assert.True(await TriggerExistsAsync(connection));
            await DeleteDropHistoryAsync(connection);
        }

        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await HistoryHasAsync(connection, DropMigrationId));

            // Bridge already absent: forced re-run is a clean no-op.
            await DeleteDropHistoryAsync(connection);
        }

        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await HistoryHasAsync(connection, DropMigrationId));
            Assert.True(await StoreIdIsNotNullAsync(connection));
        }
    }

    private async Task SeedAsync()
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreAId, "Drop1036 A", "1 A St", null, null, null, null, null, null, "drop-1036-a", now));
        context.Stores.Add(new Store(StoreBId, "Drop1036 B", "1 B St", null, null, null, null, null, null, "drop-1036-b", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Drop1036" });
        context.Products.Add(new Product(ProductId, "DROP1036", "P", null, UnitType.Unit, 0.21m, CategoryId, now, true));
        foreach (var (orderId, storeId) in new[] { (OrderAId, StoreAId), (OrderBId, StoreBId) })
        {
            context.EcommerceOrders.Add(new EcommerceOrder(
                orderId, storeId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 0m, 10m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now));
        }

        await context.SaveChangesAsync();
    }

    /// <summary>The master app's INSERT shape: no <c>StoreId</c> column at all.</summary>
    private static Task InsertMasterShapedAsync(NpgsqlConnection connection, Guid id, Guid orderId) =>
        ExecAsync(connection, $"""
            INSERT INTO "PaymentTransactions"
                ("Id", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
            VALUES
                ('{id}', '{orderId}', 'MercadoPago', 'drop-1036-{id:N}', 10, 0, now(), NULL);
            """);

    private static Task InsertWithStoreIdAsync(NpgsqlConnection connection, Guid id, Guid orderId, Guid storeId) =>
        ExecAsync(connection, $"""
            INSERT INTO "PaymentTransactions"
                ("Id", "StoreId", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
            VALUES
                ('{id}', '{storeId}', '{orderId}', 'MercadoPago', 'drop-1036-{id:N}', 10, 0, now(), NULL);
            """);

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

    private static async Task<Guid?> StoreIdOfAsync(NpgsqlConnection connection, Guid id)
    {
        await using var cmd = new NpgsqlCommand(
            """SELECT "StoreId" FROM "PaymentTransactions" WHERE "Id" = @id""", connection);
        cmd.Parameters.AddWithValue("id", id);
        var value = await cmd.ExecuteScalarAsync();
        return value is Guid g ? g : null;
    }

    private static async Task<bool> HistoryHasAsync(NpgsqlConnection connection, string migrationId)
    {
        await using var cmd = new NpgsqlCommand(
            """SELECT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = @m)""", connection);
        cmd.Parameters.AddWithValue("m", migrationId);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    // BEFORE (2) | ROW (1) | INSERT (4) | UPDATE (16) = 23, enabled, no column list (tgattr empty).
    private static Task<bool> TriggerExistsAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"""
            SELECT EXISTS (
                SELECT 1 FROM pg_trigger t
                JOIN pg_class c ON c.oid = t.tgrelid
                JOIN pg_proc p ON p.oid = t.tgfoid
                WHERE t.tgname = '{TriggerName}' AND c.relname = 'PaymentTransactions'
                  AND p.proname = '{FunctionName}' AND t.tgenabled = 'O'
                  AND t.tgtype::int = 23 AND cardinality(t.tgattr::int2[]) = 0)
            """);

    private static Task<bool> FunctionExistsAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"SELECT to_regprocedure('public.{FunctionName}()') IS NOT NULL");

    private static Task<bool> FunctionShapeIsPinnedAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"""
            SELECT NOT p.prosecdef
               AND p.proconfig = ARRAY['search_path=pg_catalog, public, pg_temp']
            FROM pg_proc p WHERE p.oid = 'public.{FunctionName}()'::regprocedure
            """);

    private static Task<bool> FunctionIsExecutableByPublicAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, $"""
            SELECT EXISTS (
                SELECT 1 FROM pg_proc p, aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) a
                WHERE p.oid = 'public.{FunctionName}()'::regprocedure
                  AND a.grantee = 0 AND a.privilege_type = 'EXECUTE')
            """);

    private static Task<long> NonOwnerFunctionAclEntriesAsync(NpgsqlConnection connection) =>
        ScalarAsync<long>(connection, $"""
            SELECT count(*) FROM pg_proc p, aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) a
            WHERE p.oid = 'public.{FunctionName}()'::regprocedure AND a.grantee <> p.proowner
            """);

    private static Task<bool> StoreIdIsNotNullAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, """
            SELECT a.attnotnull FROM pg_attribute a
            WHERE a.attrelid = 'public."PaymentTransactions"'::regclass AND a.attname = 'StoreId' AND NOT a.attisdropped
            """);

    private static Task<bool> ConstraintExistsAsync(NpgsqlConnection connection, string name) =>
        ScalarAsync<bool>(connection, $"""
            SELECT EXISTS (
                SELECT 1 FROM pg_constraint
                WHERE conrelid = 'public."PaymentTransactions"'::regclass AND conname = '{name}' AND convalidated)
            """);
}
