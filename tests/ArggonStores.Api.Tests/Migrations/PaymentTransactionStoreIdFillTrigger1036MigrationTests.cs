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








public class PaymentTransactionStoreIdFillTrigger1036MigrationTests : IAsyncLifetime
{
    private const string DatabaseName = "payment_transaction_storeid_fill_trigger_1036_tests";
    private const string FillMigrationSuffix = "AddPaymentTransactionStoreIdFillTrigger1036";
    private const string ContractMigrationSuffix = "AddPaymentTransactionStoreId1036";
    private const string ValidateMigrationSuffix = "ValidatePaymentTransactionStoreId1036";
    private const string W3TargetMigration = "20261103140000_AddWebhookEventsPlatformProviderReferenceUnique";
    private const string W4TargetMigration = "20261110140000_RevokeNonAppDefinerExecute1291";
    private const string StoreIdNotNullCheck = "CK_PaymentTransactions_StoreId_NotNull";
    private const string FunctionName = AddPaymentTransactionStoreIdFillTrigger1036.FunctionName;
    private const string TriggerName = AddPaymentTransactionStoreIdFillTrigger1036.TriggerName;

    private static readonly Guid StoreAId = Guid.Parse("10361000-0000-0000-0000-00000000000a");
    private static readonly Guid StoreBId = Guid.Parse("10361000-0000-0000-0000-00000000000b");
    private static readonly Guid CategoryId = Guid.Parse("10361000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("10361000-0000-0000-0000-000000000003");
    private static readonly Guid OrderAId = Guid.Parse("10361000-0000-0000-0000-0000000000a1");
    private static readonly Guid OrderBId = Guid.Parse("10361000-0000-0000-0000-0000000000b1");
    private static readonly Guid MissingOrderId = Guid.Parse("10361000-0000-0000-0000-00000000dead");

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

    [Fact]
    public void FillMigration_SitsStrictlyBetweenW3TargetAndTheContractMigration()
    {
        using var context = CreateContext();
        var ids = context.Database.GetMigrations().ToList();
        var w3 = ids.IndexOf(W3TargetMigration);
        var fill = IndexOf(ids, FillMigrationSuffix);
        var contract = IndexOf(ids, ContractMigrationSuffix);

        Assert.True(w3 >= 0);
        Assert.Equal(w3 + 1, fill);
        Assert.Equal(fill + 1, contract);
        Assert.Equal("20261103180000_" + FillMigrationSuffix, ids[fill]);
    }



    [Fact]
    public async Task BeforeM27_CreatesColumn_ThenM27NoOpsTheAdd_AndBackfillsLegacyRows()
    {
        await MigrateToAsync(W3TargetMigration);
        var legacy = Guid.NewGuid();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await ColumnExistsAsync(connection));
            await InsertMasterShapedAsync(connection, legacy, OrderAId);
        }

        await MigrateToAsync(MigrationId(FillMigrationSuffix));
        await using (var connection = await OpenAsync())
        {
            Assert.True(await ColumnExistsAsync(connection));
            Assert.False(await StoreIdIsNotNullAsync(connection));
            Assert.True(await TriggerExistsAsync(connection));
            Assert.Null(await StoreIdOfAsync(connection, legacy));

            var fresh = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, fresh, OrderBId);
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, fresh));
        }

        await MigrateToAsync(MigrationId(ContractMigrationSuffix));
        await using (var connection = await OpenAsync())
        {
            Assert.Equal(1L, await ScalarAsync<long>(connection, """
                SELECT count(*) FROM pg_attribute
                WHERE attrelid = 'public."PaymentTransactions"'::regclass AND attname = 'StoreId' AND NOT attisdropped
                """));
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, legacy));
            Assert.True(await ConstraintExistsAsync(connection, StoreIdNotNullCheck));


            var underCheck = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, underCheck, OrderAId);
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, underCheck));
        }

        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.True(await StoreIdIsNotNullAsync(connection));
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, legacy));
        }
    }



    [Fact]
    public async Task OutOfOrder_OnDatabaseAlreadyPastM28_AppliesAndFills()
    {
        await using (var connection = await OpenAsync())
        {


            await ExecAsync(connection, $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON "PaymentTransactions";
                DROP FUNCTION IF EXISTS public.{FunctionName}();
                DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{MigrationId(FillMigrationSuffix)}';
                """);
            Assert.True(await StoreIdIsNotNullAsync(connection));
            Assert.False(await ConstraintExistsAsync(connection, StoreIdNotNullCheck));
            Assert.True(await HistoryHasAsync(connection, MigrationId(ValidateMigrationSuffix)));

            var ex = await Assert.ThrowsAsync<PostgresException>(
                () => InsertMasterShapedAsync(connection, Guid.NewGuid(), OrderAId));
            Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        }

        await using (var context = CreateContext())
        {
            Assert.Equal(
                new[] { MigrationId(FillMigrationSuffix) },
                (await context.Database.GetPendingMigrationsAsync()).ToList());
        }

        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.True(await TriggerExistsAsync(connection));
            Assert.True(await StoreIdIsNotNullAsync(connection));
            Assert.True(await HistoryHasAsync(connection, MigrationId(FillMigrationSuffix)));
            var filled = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, filled, OrderAId);
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, filled));
        }
    }


    [Fact]
    public async Task FillsOnlyWhenNull_AndNeverOverridesASuppliedValue()
    {

        await MigrateToAsync(W3TargetMigration);
        await MigrateToAsync(MigrationId(FillMigrationSuffix));
        var mismatched = Guid.NewGuid();
        await using (var connection = await OpenAsync())
        {
            await InsertWithStoreIdAsync(connection, mismatched, OrderAId, StoreBId);
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, mismatched));
            await ExecAsync(connection, $"""UPDATE "PaymentTransactions" SET "Status" = 1 WHERE "Id" = '{mismatched}'""");
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, mismatched));


            await ExecAsync(connection, $"""DELETE FROM "PaymentTransactions" WHERE "Id" = '{mismatched}'""");
        }



        await MigrateToAsync(W4TargetMigration);
        await using (var connection = await OpenAsync())
        {
            var nullFilled = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, nullFilled, OrderBId);
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, nullFilled));

            var explicitNull = Guid.NewGuid();
            await ExecAsync(connection, $"""
                INSERT INTO "PaymentTransactions"
                    ("Id", "StoreId", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
                VALUES ('{explicitNull}', NULL, '{OrderAId}', 'MercadoPago', 'fill-1036-n', 10, 0, now(), NULL);
                """);
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, explicitNull));

            var matching = Guid.NewGuid();
            await InsertWithStoreIdAsync(connection, matching, OrderAId, StoreAId);
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, matching));


            var insert = await Assert.ThrowsAsync<PostgresException>(
                () => InsertWithStoreIdAsync(connection, Guid.NewGuid(), OrderAId, StoreBId));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, insert.SqlState);
            var update = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, $"""
                UPDATE "PaymentTransactions" SET "StoreId" = '{StoreBId}' WHERE "Id" = '{matching}'
                """));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, update.SqlState);


            await ExecAsync(connection, $"""UPDATE "PaymentTransactions" SET "StoreId" = NULL WHERE "Id" = '{matching}'""");
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, matching));
        }
    }


    [Fact]
    public async Task MissingParentOrder_Raises_OnInsertAndUpdate()
    {

        await MigrateToAsync(W4TargetMigration);
        await using (var connection = await OpenAsync())
        {
            var insert = await Assert.ThrowsAsync<PostgresException>(
                () => InsertMasterShapedAsync(connection, Guid.NewGuid(), MissingOrderId));
            AssertFillRaised(insert, MissingOrderId);

            var existing = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, existing, OrderAId);
            var update = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, $"""
                UPDATE "PaymentTransactions" SET "EcommerceOrderId" = '{MissingOrderId}', "StoreId" = NULL
                WHERE "Id" = '{existing}'
                """));
            AssertFillRaised(update, MissingOrderId);
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, existing));
        }
    }


    [Fact]
    public async Task ParentOrderWithNullStoreId_Raises()
    {

        await MigrateToAsync(W4TargetMigration);
        await using var connection = await OpenAsync();



        await ExecAsync(connection, $"""
            ALTER TABLE "EcommerceOrders" ALTER COLUMN "StoreId" DROP NOT NULL;
            UPDATE "EcommerceOrders" SET "StoreId" = NULL WHERE "Id" = '{OrderAId}';
            """);

        var id = Guid.NewGuid();
        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertMasterShapedAsync(connection, id, OrderAId));
        AssertFillRaised(ex, OrderAId);
        Assert.Equal(0L, await ScalarAsync<long>(connection, $"""SELECT count(*) FROM "PaymentTransactions" WHERE "Id" = '{id}'"""));
    }


    [Fact]
    public async Task Rerun_WithTriggerFunctionAndColumnPresent_IsIdempotent()
    {
        for (var run = 0; run < 2; run++)
        {
            await using (var connection = await OpenAsync())
            {



                await ExecAsync(connection, $"""
                    DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{MigrationId(FillMigrationSuffix)}';
                    """);
            }

            await MigrateToHeadAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.Equal(1L, await ScalarAsync<long>(connection, $"""
                SELECT count(*) FROM pg_trigger WHERE tgrelid = 'public."PaymentTransactions"'::regclass AND tgname = '{TriggerName}'
                """));
            Assert.Equal(1L, await ScalarAsync<long>(connection, $"""
                SELECT count(*) FROM pg_proc WHERE pronamespace = 'public'::regnamespace AND proname = '{FunctionName}'
                """));
            Assert.True(await HistoryHasAsync(connection, MigrationId(FillMigrationSuffix)));
            Assert.True(await FunctionShapeIsPinnedAsync(connection));
            Assert.False(await FunctionIsExecutableByPublicAsync(connection));

            var filled = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, filled, OrderBId);
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, filled));
        }
    }




    [Fact]
    public async Task FunctionAcl_IsOwnerOnly_EvenWithAMigratorDefaultAclGrantee()
    {
        var api = "fill1036_api_" + Guid.NewGuid().ToString("N")[..8];
        await using var connection = await OpenAsync();
        await ExecAsync(connection, $"""
            CREATE ROLE {api} NOLOGIN;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT EXECUTE ON FUNCTIONS TO {api};
            """);
        try
        {
            await ExecAsync(connection, $"""
                DROP TRIGGER IF EXISTS {TriggerName} ON "PaymentTransactions";
                DROP FUNCTION IF EXISTS public.{FunctionName}();
                DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{MigrationId(FillMigrationSuffix)}';
                CREATE FUNCTION public.fill1036_probe() RETURNS int LANGUAGE sql AS 'SELECT 1';
                """);

            Assert.True(await ScalarAsync<bool>(connection, $"SELECT has_function_privilege('{api}', 'public.fill1036_probe()', 'EXECUTE')"));
            await ExecAsync(connection, "DROP FUNCTION public.fill1036_probe();");

            await MigrateToHeadAsync();

            Assert.True(await TriggerExistsAsync(connection));
            Assert.False(await ScalarAsync<bool>(connection, $"SELECT has_function_privilege('{api}', 'public.{FunctionName}()', 'EXECUTE')"));
            Assert.False(await ScalarAsync<bool>(connection, $"SELECT has_function_privilege('arggon_app', 'public.{FunctionName}()', 'EXECUTE')"));
            Assert.False(await FunctionIsExecutableByPublicAsync(connection));
            Assert.Equal(0L, await ScalarAsync<long>(connection, $"""
                SELECT count(*) FROM pg_proc p, aclexplode(p.proacl) a
                WHERE p.oid = 'public.{FunctionName}()'::regprocedure AND a.grantee <> p.proowner
                """));


            var filled = Guid.NewGuid();
            await ExecAsync(connection, "SET ROLE arggon_app;");
            await InsertMasterShapedAsync(connection, filled, OrderAId);
            await ExecAsync(connection, "RESET ROLE;");
            Assert.Equal(StoreAId, await StoreIdOfAsync(connection, filled));
        }
        finally
        {
            await ExecAsync(connection, $"""
                RESET ROLE;
                ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE EXECUTE ON FUNCTIONS FROM {api};
                DROP OWNED BY {api};
                DROP ROLE {api};
                """);
        }
    }




    [Fact]
    public async Task Down_DropsOnlyTriggerAndFunction_AndW4DownsStillWork()
    {
        await MigrateToAsync(W3TargetMigration);
        await MigrateToAsync(MigrationId(FillMigrationSuffix));
        var kept = Guid.NewGuid();
        await using (var connection = await OpenAsync())
        {
            await InsertMasterShapedAsync(connection, kept, OrderBId);
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, kept));
        }

        await MigrateToAsync(W3TargetMigration);
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await ColumnExistsAsync(connection));
            Assert.Equal(StoreBId, await StoreIdOfAsync(connection, kept));


            var unfilled = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, unfilled, OrderAId);
            Assert.Null(await StoreIdOfAsync(connection, unfilled));
        }



        await MigrateToHeadAsync();
        await MigrateToAsync(MigrationId(FillMigrationSuffix));
        await using (var connection = await OpenAsync())
        {
            Assert.False(await ColumnExistsAsync(connection));
            Assert.True(await TriggerExistsAsync(connection));
            var noColumn = Guid.NewGuid();
            await InsertMasterShapedAsync(connection, noColumn, OrderAId);
            await ExecAsync(connection, $"""UPDATE "PaymentTransactions" SET "Status" = 1 WHERE "Id" = '{noColumn}'""");
        }


        await MigrateToHeadAsync();
        await MigrateToAsync(W3TargetMigration);
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.False(await ColumnExistsAsync(connection));
        }



        await MigrateToHeadAsync();
        await using (var connection = await OpenAsync())
        {
            Assert.False(await TriggerExistsAsync(connection));
            Assert.False(await FunctionExistsAsync(connection));
            Assert.True(await StoreIdIsNotNullAsync(connection));
        }
    }



    [Fact]
    public async Task AfterW3TriggerW4_OldAppInsertAsAppRole_GetsParentStoreId()
    {
        await MigrateToAsync(W3TargetMigration);
        await MigrateToAsync(MigrationId(FillMigrationSuffix));
        await MigrateToAsync(W4TargetMigration);

        await using var connection = await OpenAsync();
        Assert.True(await HistoryHasAsync(connection, W4TargetMigration));
        Assert.True(await StoreIdIsNotNullAsync(connection));
        await ExecAsync(connection, "SET ROLE arggon_app;");
        Assert.Equal("arggon_app", await ScalarAsync<string>(connection, "SELECT current_user::text"));

        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await InsertMasterShapedAsync(connection, a, OrderAId);
        await InsertMasterShapedAsync(connection, b, OrderBId);
        await ExecAsync(connection, $"""UPDATE "PaymentTransactions" SET "Status" = 1 WHERE "Id" = '{a}'""");
        await ExecAsync(connection, "RESET ROLE;");

        Assert.Equal(StoreAId, await StoreIdOfAsync(connection, a));
        Assert.Equal(StoreBId, await StoreIdOfAsync(connection, b));
    }

    private static void AssertFillRaised(PostgresException ex, Guid orderId)
    {
        Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        Assert.Contains("#1036: cannot derive PaymentTransactions.StoreId", ex.MessageText);
        Assert.Contains(orderId.ToString(), ex.MessageText);
    }

    private async Task SeedAsync()
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreAId, "Fill1036 A", "1 A St", null, null, null, null, null, null, "fill-1036-a", now));
        context.Stores.Add(new Store(StoreBId, "Fill1036 B", "1 B St", null, null, null, null, null, null, "fill-1036-b", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Fill1036" });
        context.Products.Add(new Product(ProductId, "FILL1036", "P", null, UnitType.Unit, 0.21m, CategoryId, now, true));
        foreach (var (orderId, storeId) in new[] { (OrderAId, StoreAId), (OrderBId, StoreBId) })
        {
            context.EcommerceOrders.Add(new EcommerceOrder(
                orderId, storeId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 0m, 10m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now));
        }

        await context.SaveChangesAsync();
    }


    private static Task InsertMasterShapedAsync(NpgsqlConnection connection, Guid id, Guid orderId) =>
        ExecAsync(connection, $"""
            INSERT INTO "PaymentTransactions"
                ("Id", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
            VALUES
                ('{id}', '{orderId}', 'MercadoPago', 'fill-1036-{id:N}', 10, 0, now(), NULL);
            """);

    private static Task InsertWithStoreIdAsync(NpgsqlConnection connection, Guid id, Guid orderId, Guid storeId) =>
        ExecAsync(connection, $"""
            INSERT INTO "PaymentTransactions"
                ("Id", "StoreId", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
            VALUES
                ('{id}', '{storeId}', '{orderId}', 'MercadoPago', 'fill-1036-{id:N}', 10, 0, now(), NULL);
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

    private string MigrationId(string suffix)
    {
        using var context = CreateContext();
        var ids = context.Database.GetMigrations().ToList();
        return ids[IndexOf(ids, suffix)];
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

    private static Task<bool> ColumnExistsAsync(NpgsqlConnection connection) =>
        ScalarAsync<bool>(connection, """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'PaymentTransactions' AND column_name = 'StoreId')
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
                WHERE conrelid = 'public."PaymentTransactions"'::regclass AND conname = '{name}')
            """);
}
