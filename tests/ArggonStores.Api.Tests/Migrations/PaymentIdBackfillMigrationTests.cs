using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #759 (Data): real-Postgres checks for the payment-id migrations, the
/// backfill-payment-ids job (counts, dry-run, duplicate failure, idempotent re-run,
/// global unique index) and the lock-guarded write paths (concurrent insert of the
/// same payment id, conditional SaveOutcome, stock restore claimed once), plus Down.
/// Rows are seeded in the pre-#759 shape: the MP payment id lives in ProviderReference.
/// </summary>
public class PaymentIdBackfillMigrationTests : IAsyncLifetime
{
    private const string SchemaMigrationSuffix = "AddPaymentIdsAndOrderAttention";
    private const string DatabaseName = "payment_id_backfill_migration_tests";

    private static readonly Guid StoreId = Guid.Parse("75900000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("75900000-0000-0000-0000-000000000002");
    private static readonly Guid ProductA = Guid.Parse("75900000-0000-0000-0000-000000000003");
    private static readonly Guid ProductB = Guid.Parse("75900000-0000-0000-0000-000000000004");

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
        await SeedBaseAsync();
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    // ── backfill ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Backfill_CopiesNumericRefsOnly_CreatesIndex_AndRerunIsIdempotent()
    {
        var numeric1 = await SeedOrderWithRowAsync("1001", PaymentStatus.Paid);
        var numeric2 = await SeedOrderWithRowAsync("1002", PaymentStatus.Paid);
        var preference = await SeedOrderWithRowAsync("pref-abc-123", PaymentStatus.Pending);
        var empty = await SeedOrderWithRowAsync(null, PaymentStatus.Pending);

        await using var connection = await OpenAsync();
        Assert.Equal(2, await PaymentIdBackfill.CountCandidatesAsync(connection));

        var result = await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions { BatchSize = 1 });

        Assert.Equal(2, result.Candidates);
        Assert.Equal(2, result.Updated);
        Assert.True(result.Batches >= 2);
        Assert.Empty(result.Duplicates);
        Assert.True(result.IndexCreated);
        Assert.True(await IndexIsValidAsync(connection));

        await using (var context = CreateContext())
        {
            var rows = await context.PaymentTransactions.AsNoTracking().ToDictionaryAsync(t => t.Id);
            Assert.Equal("1001", rows[numeric1].ProviderPaymentId);
            Assert.Equal("1001", rows[numeric1].ProviderReference);
            Assert.Equal("1002", rows[numeric2].ProviderPaymentId);
            Assert.Null(rows[preference].ProviderPaymentId);
            Assert.Equal("pref-abc-123", rows[preference].ProviderReference);
            Assert.Null(rows[empty].ProviderPaymentId);
        }

        var rerun = await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());
        Assert.Equal(0, rerun.Candidates);
        Assert.Equal(0, rerun.Updated);
        Assert.True(await IndexIsValidAsync(connection));
    }

    [Fact]
    public async Task Backfill_DryRun_ChangesNothing()
    {
        var row = await SeedOrderWithRowAsync("3001", PaymentStatus.Paid);
        await using var connection = await OpenAsync();

        var result = await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions { DryRun = true });

        Assert.Equal(1, result.Candidates);
        Assert.Equal(0, result.Updated);
        Assert.False(result.IndexCreated);
        Assert.False(await IndexExistsAsync(connection));
        await using var context = CreateContext();
        Assert.Null((await context.PaymentTransactions.AsNoTracking().SingleAsync(t => t.Id == row)).ProviderPaymentId);
    }

    [Fact]
    public async Task Backfill_DuplicatePaymentIds_FailsListingIds_AndChangesNothing()
    {
        var a = await SeedOrderWithRowAsync("2000", PaymentStatus.Paid);
        var b = await SeedOrderWithRowAsync("2000", PaymentStatus.Paid);
        var other = await SeedOrderWithRowAsync("2001", PaymentStatus.Paid);
        await using var connection = await OpenAsync();

        var ex = await Assert.ThrowsAsync<PaymentIdDuplicatesFoundException>(
            () => PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions()));

        var duplicate = Assert.Single(ex.Duplicates);
        Assert.Equal("2000", duplicate.ProviderPaymentId);
        Assert.Equal(new[] { a, b }.OrderBy(x => x), duplicate.TransactionIds.OrderBy(x => x));
        Assert.Contains(a.ToString(), ex.Message);
        Assert.False(await IndexExistsAsync(connection));
        await using var context = CreateContext();
        Assert.Null((await context.PaymentTransactions.AsNoTracking().SingleAsync(t => t.Id == other)).ProviderPaymentId);
    }

    // ── unique index / concurrency ─────────────────────────────────────────

    [Fact]
    public async Task AfterBackfill_ConcurrentInsertOfSamePaymentId_ExactlyOneWins_LoserIsUniqueViolationOnIndex()
    {
        await using (var connection = await OpenAsync())
        {
            await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());
        }

        var orderA = await SeedOrderWithRowAsync(null, PaymentStatus.Pending);
        var orderB = await SeedOrderWithRowAsync(null, PaymentStatus.Pending);
        var orderIdA = await OrderIdOfAsync(orderA);
        var orderIdB = await OrderIdOfAsync(orderB);

        async Task<Exception?> InsertAsync(Guid orderId)
        {
            await using var context = CreateContext();
            var row = new PaymentTransaction(Guid.NewGuid(), orderId, "MercadoPago", 10m, PaymentStatus.Pending, DateTime.UtcNow);
            row.RecordProviderPayment("9999", PaymentStatus.Paid, "approved", DateTime.UtcNow);
            context.PaymentTransactions.Add(row);
            return await Record.ExceptionAsync(() => context.SaveChangesAsync());
        }

        var results = await Task.WhenAll(InsertAsync(orderIdA), InsertAsync(orderIdB));

        Assert.Single(results, r => r is null);
        var loser = Assert.IsType<DbUpdateException>(Assert.Single(results, r => r is not null));
        Assert.True(new NpgsqlDbExceptionInspector().IsUniqueViolationOn(loser, PaymentTransaction.ProviderPaymentIdUniqueIndexName));
        await using var verify = CreateContext();
        Assert.Equal(1, await verify.PaymentTransactions.CountAsync(t => t.ProviderPaymentId == "9999"));
    }

    [Fact]
    public async Task StockRestoreClaim_SucceedsOnce_AndStockMovementBackstopRejectsSecondRestore()
    {
        var row = await SeedOrderWithRowAsync("4001", PaymentStatus.Paid);
        var orderId = await OrderIdOfAsync(row);

        bool first, second;
        await using (var c1 = CreateContext())
        {
            first = await new OrderRepository(c1).TryClaimStockRestoreAsync(orderId, DateTime.UtcNow);
        }
        await using (var c2 = CreateContext())
        {
            second = await new OrderRepository(c2).TryClaimStockRestoreAsync(orderId, DateTime.UtcNow);
        }
        Assert.True(first);
        Assert.False(second);

        await using var context = CreateContext();
        context.StockMovements.Add(RestoreMovement(orderId));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        context.StockMovements.Add(RestoreMovement(orderId));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.True(new NpgsqlDbExceptionInspector().IsUniqueViolationOn(ex, StockMovement.OrderStockRestoreUniqueIndexName));
    }

    [Fact]
    public async Task SaveOutcome_IsConditionalOnTheClaimedLease()
    {
        await using (var seed = CreateContext())
        {
            Assert.True(await new WebhookEventRepository(seed).AddAsync(new WebhookEvent(Guid.NewGuid(), "MercadoPago", "5001", "{}", DateTime.UtcNow, StoreId)));
        }

        var now = DateTime.UtcNow;
        await using var workerA = CreateContext();
        var repoA = new WebhookEventRepository(workerA);
        var claimedA = Assert.Single(await repoA.ClaimPendingAsync(10, now, TimeSpan.FromMinutes(1)));

        // Worker A's lease expires and worker B reclaims the event.
        await using var workerB = CreateContext();
        var repoB = new WebhookEventRepository(workerB);
        var claimedB = Assert.Single(await repoB.ClaimPendingAsync(10, now.AddMinutes(2), TimeSpan.FromMinutes(5)));

        claimedA.MarkProcessed();
        Assert.False(await repoA.SaveOutcomeAsync(claimedA));

        claimedB.MarkFailed("boom");
        Assert.True(await repoB.SaveOutcomeAsync(claimedB));

        await using var verify = CreateContext();
        var stored = await verify.WebhookEvents.AsNoTracking().SingleAsync();
        Assert.Equal(claimedB.Status, stored.Status);
        Assert.Equal("boom", stored.LastError);
    }

    // ── Down ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Down_ToPreviousMigration_DropsTheNewSchema_AndUpAgainWorks()
    {
        await SeedOrderWithRowAsync("6001", PaymentStatus.Paid);
        await using (var connection = await OpenAsync())
        {
            await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, SchemaMigrationSuffix));
        }

        await using (var connection = await OpenAsync())
        {
            Assert.False(await ColumnExistsAsync(connection, "PaymentTransactions", "ProviderPaymentId"));
            Assert.False(await ColumnExistsAsync(connection, "EcommerceOrders", "AttentionReason"));
            Assert.False(await ColumnExistsAsync(connection, "StockMovements", "Reason"));
            Assert.False(await IndexExistsAsync(connection));
            await using var count = new NpgsqlCommand("SELECT count(*) FROM \"PaymentTransactions\" WHERE \"ProviderReference\" = '6001'", connection);
            Assert.Equal(1L, (long)(await count.ExecuteScalarAsync())!);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }
        await using (var connection = await OpenAsync())
        {
            Assert.True(await ColumnExistsAsync(connection, "PaymentTransactions", "ProviderPaymentId"));
            var result = await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());
            Assert.Equal(1, result.Updated);
        }
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    private static StockMovement RestoreMovement(Guid orderId) => new()
    {
        Id = Guid.NewGuid(),
        StoreId = StoreId,
        ProductId = ProductA,
        Quantity = 1m,
        Type = MovementType.Inbound,
        Notes = "restore",
        CreatedAt = DateTime.UtcNow,
        EcommerceOrderId = orderId,
        Reason = StockMovementReason.OrderStockRestore,
    };

    private async Task SeedBaseAsync()
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Backfill Store", "1 Test St", null, null, null, null, null, null, "backfill-759", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Backfill" });
        context.Products.Add(new Product(ProductA, "BF759A", "A", null, UnitType.Unit, 0.21m, CategoryId, now, true));
        context.Products.Add(new Product(ProductB, "BF759B", "B", null, UnitType.Unit, 0.21m, CategoryId, now, true));
        await context.SaveChangesAsync();
    }

    /// <summary>Seeds a multi-item order with one payment row; returns the row id.</summary>
    private async Task<Guid> SeedOrderWithRowAsync(string? providerReference, PaymentStatus status)
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        var rowId = Guid.NewGuid();
        var paid = status == PaymentStatus.Paid;
        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.Empty, null!, "Jane", "jane@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 30m, 0m, 30m, now,
            paid ? EcommerceOrderStatus.Paid : EcommerceOrderStatus.PendingPayment, status, paid ? now : null, now)
        {
            Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), ProductA, "A", "", 10m, 1m, 0m, 10m, 0m, 10m),
                new EcommerceOrderItem(Guid.NewGuid(), ProductB, "B", "", 10m, 2m, 0m, 20m, 0m, 20m),
            ],
            PaymentTransactions =
            [
                new PaymentTransaction(rowId, "MercadoPago", 30m, status, now, providerReference, null, paid ? now : null),
            ],
        };
        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();
        return rowId;
    }

    private async Task<Guid> OrderIdOfAsync(Guid rowId)
    {
        await using var context = CreateContext();
        return await context.PaymentTransactions.AsNoTracking().Where(t => t.Id == rowId).Select(t => t.EcommerceOrderId).SingleAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<bool> IndexExistsAsync(NpgsqlConnection connection)
    {
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM pg_class WHERE relname = @n AND relkind = 'i'", connection);
        cmd.Parameters.AddWithValue("n", PaymentTransaction.ProviderPaymentIdUniqueIndexName);
        return (long)(await cmd.ExecuteScalarAsync())! == 1;
    }

    private static async Task<bool> IndexIsValidAsync(NpgsqlConnection connection)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT i.indisvalid AND i.indisunique FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE c.relname = @n", connection);
        cmd.Parameters.AddWithValue("n", PaymentTransaction.ProviderPaymentIdUniqueIndexName);
        return await cmd.ExecuteScalarAsync() is true;
    }

    private static async Task<bool> ColumnExistsAsync(NpgsqlConnection connection, string table, string column)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = @t AND column_name = @c", connection);
        cmd.Parameters.AddWithValue("t", table);
        cmd.Parameters.AddWithValue("c", column);
        return (long)(await cmd.ExecuteScalarAsync())! == 1;
    }

    private static string GetMigrationBefore(PosDbContext context, string suffix)
    {
        var migrations = context.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith(suffix, StringComparison.Ordinal));
        Assert.True(index > 0, $"Migration '{suffix}' not found.");
        return migrations[index - 1];
    }

    private PosDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(_connectionString).Options);
}
