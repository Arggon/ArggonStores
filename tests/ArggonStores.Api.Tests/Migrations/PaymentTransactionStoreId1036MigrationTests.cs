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
/// #1036 / ADR-0008 S4 (Reviewer L3): backfill from EcommerceOrders and fail-closed
/// orphan path for AddPaymentTransactionStoreId1036 + ValidatePaymentTransactionStoreId1036.
/// </summary>
public class PaymentTransactionStoreId1036MigrationTests : IAsyncLifetime
{
    private const string AddMigrationSuffix = "AddPaymentTransactionStoreId1036";

    // #1036 fill trigger (20261103180000) sits right before M27 and creates the nullable column;
    // these tests start from the state before both so the column is absent.
    private const string FillTriggerMigrationSuffix = "AddPaymentTransactionStoreIdFillTrigger1036";
    private const string DatabaseName = "payment_transaction_storeid_1036_migration_tests";

    private static readonly Guid StoreId = Guid.Parse("10360000-0000-0000-0000-000000000001");
    private static readonly Guid StoreBId = Guid.Parse("10360000-0000-0000-0000-0000000000bb");
    private static readonly Guid CategoryId = Guid.Parse("10360000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("10360000-0000-0000-0000-000000000003");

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
            await SeedCatalogAsync();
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
    public async Task Up_BackfillsStoreId_FromParentOrder_AndEnforcesCompositeFk()
    {
        var orderId = Guid.Parse("10360000-0000-0000-0000-0000000000a1");
        var paymentId = Guid.Parse("10360000-0000-0000-0000-0000000000b1");
        await SeedOrderWithPaymentAsync(orderId, paymentId, StoreId);

        await using (var context = CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(GetMigrationBefore(context, FillTriggerMigrationSuffix));
        }

        await using (var connection = await OpenAsync())
        {
            Assert.False(await ColumnExistsAsync(connection, "PaymentTransactions", "StoreId"));
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.True(await ColumnExistsAsync(connection, "PaymentTransactions", "StoreId"));
            await using var cmd = new NpgsqlCommand(
                """SELECT "StoreId" FROM "PaymentTransactions" WHERE "Id" = @id""",
                connection);
            cmd.Parameters.AddWithValue("id", paymentId);
            Assert.Equal(StoreId, (Guid)(await cmd.ExecuteScalarAsync())!);

            // L1: denorm drift rejected by composite FK after VALIDATE.
            var drift = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, $"""
                UPDATE "PaymentTransactions" SET "StoreId" = '{StoreBId}' WHERE "Id" = '{paymentId}'
                """));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, drift.SqlState);
        }
    }

    [Fact]
    public async Task Up_FailsClosed_OnOrphanPaymentRow()
    {
        var orphanPaymentId = Guid.Parse("10360000-0000-0000-0000-0000000000b2");
        var missingOrderId = Guid.Parse("10360000-0000-0000-0000-00000000dead");

        await using (var context = CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(GetMigrationBefore(context, FillTriggerMigrationSuffix));
        }

        await using (var connection = await OpenAsync())
        {
            Assert.False(await ColumnExistsAsync(connection, "PaymentTransactions", "StoreId"));

            // Drop the order FK so we can plant an orphan the backfill cannot resolve.
            await ExecAsync(connection, """
                ALTER TABLE "PaymentTransactions"
                  DROP CONSTRAINT IF EXISTS "FK_PaymentTransactions_EcommerceOrders_EcommerceOrderId";
                """);
            var now = DateTime.UtcNow.ToString("O");
            await ExecAsync(connection, $"""
                INSERT INTO "PaymentTransactions"
                    ("Id", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
                VALUES
                    ('{orphanPaymentId}', '{missingOrderId}', 'MercadoPago', 'orphan-1036', 10, 0, '{now}', NULL);
                """);
        }

        await using (var context = CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync());
            Assert.Contains("#1036 S4", ex.MessageText);
            Assert.Contains("no parent EcommerceOrder", ex.MessageText);
        }

        // Repair so Dispose can EnsureDeleted; clear partial expand if any.
        await using (var connection = await OpenAsync())
        {
            await ExecAsync(connection, $"""DELETE FROM "PaymentTransactions" WHERE "Id" = '{orphanPaymentId}'""");
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }
    }

    private async Task SeedCatalogAsync()
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "StoreId1036 A", "1 A St", null, null, null, null, null, null, "sid-1036-a", now));
        context.Stores.Add(new Store(StoreBId, "StoreId1036 B", "1 B St", null, null, null, null, null, null, "sid-1036-b", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "StoreId1036" });
        context.Products.Add(new Product(ProductId, "SID1036", "P", null, UnitType.Unit, 0.21m, CategoryId, now, true));
        await context.SaveChangesAsync();
    }

    private async Task SeedOrderWithPaymentAsync(Guid orderId, Guid paymentId, Guid storeId)
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        context.EcommerceOrders.Add(new EcommerceOrder(
            orderId, storeId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            10m, 0m, 10m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            PaymentTransactions =
            [
                new PaymentTransaction(paymentId, storeId, orderId, "MercadoPago", 10m, PaymentStatus.Pending, now, "pref-1036-bf"),
            ],
        });
        await context.SaveChangesAsync();
    }

    private PosDbContext CreateContext() =>
        new(PosDbContextFactory.CreateOptions(_connectionString));

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static string GetMigrationBefore(PosDbContext context, string suffix)
    {
        var ids = context.Database.GetMigrations().ToList();
        var idx = ids.FindIndex(id => id.EndsWith(suffix, StringComparison.Ordinal));
        if (idx <= 0)
            throw new InvalidOperationException($"Migration ending with {suffix} not found.");
        return ids[idx - 1];
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<bool> ColumnExistsAsync(NpgsqlConnection connection, string table, string column)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = @t AND column_name = @c
            """,
            connection);
        cmd.Parameters.AddWithValue("t", table);
        cmd.Parameters.AddWithValue("c", column);
        return (long)(await cmd.ExecuteScalarAsync())! == 1;
    }
}
