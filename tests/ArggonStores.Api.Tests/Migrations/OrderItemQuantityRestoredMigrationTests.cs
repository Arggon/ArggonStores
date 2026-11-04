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
/// #749 (Reviewer): real-Postgres checks for AddOrderItemQuantityRestored: default 0,
/// backfill of lines on orders that already set StockRestoredAt, the check constraint, and Down.
/// Rows are seeded at the full schema, then the migration is rolled back and re-applied.
/// </summary>
public class OrderItemQuantityRestoredMigrationTests : IAsyncLifetime
{
    private const string MigrationSuffix = "AddOrderItemQuantityRestored";
    private const string DatabaseName = "order_item_quantity_restored_migration_tests";

    private static readonly Guid StoreId = Guid.Parse("74930000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("74930000-0000-0000-0000-000000000002");
    private static readonly Guid ProductA = Guid.Parse("74930000-0000-0000-0000-000000000003");

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        // Hold a lease so another fixture's last release cannot dispose the shared container under us.
        // xUnit skips DisposeAsync when InitializeAsync throws, so release on failure here.
        SharedPostgreSqlContainer.Retain();
        try
        {
            await SeedAsync();
        }
        catch
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
            throw;
        }
    }

    private async Task SeedAsync()
    {
        _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Restored Store", "1 Test St", null, null, null, null, null, null, "restored-749", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Restored" });
        context.Products.Add(new Product(ProductA, "QR749A", "A", null, UnitType.Unit, 0.21m, CategoryId, now, true));
        await context.SaveChangesAsync();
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
    public async Task Up_DefaultsToZero_BackfillsRestoredOrders_AddsCheck_AndDownDropsColumn()
    {
        var restoredItem = await SeedOrderAsync(quantity: 3m);
        var openItem = await SeedOrderAsync(quantity: 2m);

        await using (var context = CreateContext())
        {
            var before = GetMigrationBefore(context);
            await context.GetService<IMigrator>().MigrateAsync(before);
        }

        await using (var connection = await OpenAsync())
        {
            Assert.False(await ColumnExistsAsync(connection));
            Assert.False(await CheckExistsAsync(connection));
            await ExecAsync(connection,
                """
                UPDATE "EcommerceOrders" SET "StockRestoredAt" = now()
                WHERE "Id" = (SELECT "EcommerceOrderId" FROM "EcommerceOrderItems" WHERE "Id" = @id)
                """, restoredItem);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.True(await ColumnExistsAsync(connection));
            Assert.True(await CheckExistsAsync(connection));
            Assert.Equal(3m, await QuantityRestoredAsync(connection, restoredItem));
            Assert.Equal(0m, await QuantityRestoredAsync(connection, openItem));

            var over = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection,
                """UPDATE "EcommerceOrderItems" SET "QuantityRestored" = "Quantity" + 1 WHERE "Id" = @id""", openItem));
            Assert.Equal(PostgresErrorCodes.CheckViolation, over.SqlState);

            var negative = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection,
                """UPDATE "EcommerceOrderItems" SET "QuantityRestored" = -1 WHERE "Id" = @id""", openItem));
            Assert.Equal(PostgresErrorCodes.CheckViolation, negative.SqlState);
        }
    }

    private async Task<Guid> SeedOrderAsync(decimal quantity)
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        var itemId = Guid.NewGuid();
        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 10m * quantity, 0m, 10m * quantity, now,
            EcommerceOrderStatus.Paid, PaymentStatus.Paid, now, now)
        {
            Items = [new EcommerceOrderItem(itemId, ProductA, "A", "", 10m, quantity, 0m, 10m * quantity, 0m, 10m * quantity)],
        };
        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();
        return itemId;
    }

    private static string GetMigrationBefore(PosDbContext context)
    {
        var migrations = context.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith(MigrationSuffix, StringComparison.Ordinal));
        Assert.True(index > 0, $"Migration '{MigrationSuffix}' not found.");
        return migrations[index - 1];
    }

    private static async Task<bool> ColumnExistsAsync(NpgsqlConnection connection) =>
        await CountAsync(connection,
            """SELECT count(*) FROM information_schema.columns WHERE table_name = 'EcommerceOrderItems' AND column_name = 'QuantityRestored'""") == 1;

    private static async Task<bool> CheckExistsAsync(NpgsqlConnection connection) =>
        await CountAsync(connection,
            """SELECT count(*) FROM pg_constraint WHERE conname = 'CK_EcommerceOrderItems_QuantityRestored'""") == 1;

    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<decimal> QuantityRestoredAsync(NpgsqlConnection connection, Guid itemId)
    {
        await using var cmd = new NpgsqlCommand("""SELECT "QuantityRestored" FROM "EcommerceOrderItems" WHERE "Id" = @id""", connection);
        cmd.Parameters.AddWithValue("id", itemId);
        return (decimal)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private PosDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(_connectionString).Options);
}
