using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #759 (Data): real-Postgres checks for the payment-id migrations and the
/// backfill-payment-ids job (counts, dry-run, duplicate failure, idempotent re-run,
/// valid indexes incl. INVALID-copy repair) plus Down. The runtime races live in
/// Controllers/PaymentIdConcurrencyPostgreSqlTests.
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
        SharedPostgreSqlContainer.Retain();
        try
        {
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
            await context.Database.MigrateAsync();
            await SeedBaseAsync();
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
        // #782: MigrateAsync already built the unique index; dry-run must leave it alone.
        Assert.True(await IndexIsValidAsync(connection));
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
        // #782: unique index already exists from MigrateAsync; duplicates abort before any write.
        Assert.True(await IndexIsValidAsync(connection));
        await using var context = CreateContext();
        Assert.Null((await context.PaymentTransactions.AsNoTracking().SingleAsync(t => t.Id == other)).ProviderPaymentId);
    }

    [Fact]
    public async Task Backfill_RepairsAnInvalidMigrationIndex()
    {
        await using var connection = await OpenAsync();
        var index = PaymentIdIndexes.StockRestoreBackstop;
        // Simulate an interrupted CONCURRENTLY build: mark the index INVALID.
        await using (var cmd = new NpgsqlCommand(
            $"UPDATE pg_index SET indisvalid = false WHERE indexrelid = '\"{index.Name}\"'::regclass", connection))
        {
            await cmd.ExecuteNonQueryAsync();
        }
        Assert.Equal(IndexState.Invalid, (await PaymentIdIndexes.GetStatesAsync(connection))[index.Name]);

        await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());

        var states = await PaymentIdIndexes.GetStatesAsync(connection);
        Assert.All(PaymentIdIndexes.All, i => Assert.Equal(IndexState.Valid, states[i.Name]));
    }

    [Fact]
    public async Task AfterMigrate_MigrationIndexesAreValid_AndConstraintsValidated()
    {
        await using var connection = await OpenAsync();
        var states = await PaymentIdIndexes.GetStatesAsync(connection);
        Assert.All(PaymentIdIndexes.MigrationIndexes, i => Assert.Equal(IndexState.Valid, states[i.Name]));
        Assert.All(PaymentIdIndexes.ProviderPaymentIdMigrationIndexes, i => Assert.Equal(IndexState.Valid, states[i.Name]));

        await using var cmd = new NpgsqlCommand(
            "SELECT count(*) FROM pg_constraint WHERE conname = ANY(@n) AND convalidated", connection);
        cmd.Parameters.AddWithValue("n", new[]
        {
            "CK_PaymentTransactions_RefundedAmount", "CK_EcommerceOrders_AttentionResolvedAfterRaised", "FK_EcommerceOrders_Users_AttentionResolvedBy",
        });
        Assert.Equal(3L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    // ── #786: index migration keeps valid copies, drops INVALID ones, fails fast on the lock ──

    private const string IndexMigrationSuffix = "AddAttentionAndRestoreIndexes";

    [Fact]
    public async Task IndexMigration_KeepsValidCopy_RebuildsInvalidCopy()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, IndexMigrationSuffix));
        }

        var valid = PaymentIdIndexes.AttentionResolvedBy;
        var invalid = PaymentIdIndexes.StockRestoreBackstop;
        uint validOid, invalidOid;
        await using (var connection = await OpenAsync())
        {
            await ExecAsync(connection, valid.CreateSql);
            await ExecAsync(connection, invalid.CreateSql);
            await ExecAsync(connection, $"UPDATE pg_index SET indisvalid = false WHERE indexrelid = '\"{invalid.Name}\"'::regclass");
            validOid = await OidAsync(connection, valid.Name);
            invalidOid = await OidAsync(connection, invalid.Name);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            var states = await PaymentIdIndexes.GetStatesAsync(connection);
            Assert.All(PaymentIdIndexes.MigrationIndexes, i => Assert.Equal(IndexState.Valid, states[i.Name]));
            Assert.Equal(validOid, await OidAsync(connection, valid.Name));
            Assert.NotEqual(invalidOid, await OidAsync(connection, invalid.Name));
            await using var leftovers = new NpgsqlCommand("SELECT count(*) FROM pg_class WHERE relname LIKE '%\\_inv786'", connection);
            Assert.Equal(0L, (long)(await leftovers.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task IndexMigration_FailsFast_WhenAdvisoryLockIsHeld()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, IndexMigrationSuffix));
        }

        await using (var holder = await OpenAsync())
        {
            await ExecAsync(holder, $"SELECT pg_advisory_lock({PaymentIdIndexes.AdvisoryLockKey})");
            await using var context = CreateContext();
            var ex = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync());
            Assert.Contains("Advisory lock 7590001 is held", ex.MessageText);
            await ExecAsync(holder, $"SELECT pg_advisory_unlock({PaymentIdIndexes.AdvisoryLockKey})");
        }

        NpgsqlConnection.ClearAllPools();
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }
        await using (var connection = await OpenAsync())
        {
            var states = await PaymentIdIndexes.GetStatesAsync(connection);
            Assert.All(PaymentIdIndexes.MigrationIndexes, i => Assert.Equal(IndexState.Valid, states[i.Name]));
        }
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<uint> OidAsync(NpgsqlConnection connection, string name)
    {
        await using var cmd = new NpgsqlCommand($"SELECT '\"{name}\"'::regclass::oid", connection);
        return (uint)(await cmd.ExecuteScalarAsync())!;
    }

    // ── #782: ProviderPaymentId unique index migration ───────────────────────

    private const string ProviderPaymentIdIndexMigrationSuffix = "AddProviderPaymentIdUniqueIndex";

    [Fact]
    public async Task ProviderPaymentIdIndexMigration_BuildsIndex_AndDownDropsIt()
    {
        await using (var connection = await OpenAsync())
        {
            Assert.True(await IndexIsValidAsync(connection));
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, ProviderPaymentIdIndexMigrationSuffix));
        }

        await using (var connection = await OpenAsync())
        {
            Assert.False(await IndexExistsAsync(connection));
            Assert.Equal(
                IndexState.Missing,
                (await PaymentIdIndexes.GetStatesAsync(connection))[PaymentIdIndexes.ProviderPaymentIdUnique.Name]);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.True(await IndexIsValidAsync(connection));
            Assert.Equal(
                IndexState.Valid,
                (await PaymentIdIndexes.GetStatesAsync(connection))[PaymentIdIndexes.ProviderPaymentIdUnique.Name]);
        }
    }

    [Fact]
    public async Task ProviderPaymentIdIndexMigration_FailsFast_WhenAdvisoryLockIsHeld()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, ProviderPaymentIdIndexMigrationSuffix));
        }

        await using (var holder = await OpenAsync())
        {
            await ExecAsync(holder, $"SELECT pg_advisory_lock({PaymentIdIndexes.AdvisoryLockKey})");
            await using var context = CreateContext();
            var ex = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync());
            Assert.Contains("Advisory lock 7590001 is held", ex.MessageText);
            await ExecAsync(holder, $"SELECT pg_advisory_unlock({PaymentIdIndexes.AdvisoryLockKey})");
        }

        NpgsqlConnection.ClearAllPools();
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.True(await IndexIsValidAsync(connection));
        }
    }

    [Fact]
    public async Task ProviderPaymentIdIndexMigration_AbortsOnDuplicateProviderPaymentIds()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, ProviderPaymentIdIndexMigrationSuffix));
        }

        // Two rows with the same non-null ProviderPaymentId: Up must fail before CREATE UNIQUE INDEX.
        var a = await SeedOrderWithRowAsync("782001", PaymentStatus.Paid, withItems: false);
        var b = await SeedOrderWithRowAsync("782002", PaymentStatus.Paid, withItems: false);
        await using (var connection = await OpenAsync())
        {
            await ExecAsync(connection, $"""
                UPDATE "PaymentTransactions" SET "ProviderPaymentId" = 'dup-782'
                WHERE "Id" IN ('{a}', '{b}')
                """);
        }

        await using (var context = CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync());
            Assert.Contains("duplicate (Provider, ProviderPaymentId)", ex.MessageText);
            Assert.Contains("dup-782", ex.MessageText);
        }

        await using (var connection = await OpenAsync())
        {
            Assert.False(await IndexExistsAsync(connection));
            // Migration must not be recorded as applied.
            await using var cmd = new NpgsqlCommand(
                """SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '%AddProviderPaymentIdUniqueIndex'""",
                connection);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // Resolve duplicates so the fixture can MigrateAsync cleanly for later tests / Dispose.
        await using (var connection = await OpenAsync())
        {
            await ExecAsync(connection, $"""UPDATE "PaymentTransactions" SET "ProviderPaymentId" = NULL WHERE "Id" IN ('{a}', '{b}')""");
        }

        NpgsqlConnection.ClearAllPools();
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }
    }

    [Fact]
    public async Task ProviderPaymentIdIndexMigration_KeepsValidCopy_RebuildsInvalidCopy()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, ProviderPaymentIdIndexMigrationSuffix));
        }

        var index = PaymentIdIndexes.ProviderPaymentIdUnique;
        uint validOid;
        await using (var connection = await OpenAsync())
        {
            await ExecAsync(connection, index.CreateSql);
            validOid = await OidAsync(connection, index.Name);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.Equal(IndexState.Valid, (await PaymentIdIndexes.GetStatesAsync(connection))[index.Name]);
            Assert.Equal(validOid, await OidAsync(connection, index.Name));
        }

        // INVALID leftover: Down to before, plant INVALID, Up rebuilds under a new oid.
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(GetMigrationBefore(context, ProviderPaymentIdIndexMigrationSuffix));
        }

        uint invalidOid;
        await using (var connection = await OpenAsync())
        {
            await ExecAsync(connection, index.CreateSql);
            await ExecAsync(connection, $"UPDATE pg_index SET indisvalid = false WHERE indexrelid = '\"{index.Name}\"'::regclass");
            invalidOid = await OidAsync(connection, index.Name);
            Assert.Equal(IndexState.Invalid, (await PaymentIdIndexes.GetStatesAsync(connection))[index.Name]);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using (var connection = await OpenAsync())
        {
            Assert.Equal(IndexState.Valid, (await PaymentIdIndexes.GetStatesAsync(connection))[index.Name]);
            Assert.NotEqual(invalidOid, await OidAsync(connection, index.Name));
            await using var leftovers = new NpgsqlCommand(
                """SELECT count(*) FROM pg_class WHERE relname LIKE '%\_inv782'""", connection);
            Assert.Equal(0L, (long)(await leftovers.ExecuteScalarAsync())!);
        }
    }

    // ── Down ────────────────────────────────────────────────────────────────

    [Fact]
    public void DesignTimeFactory_HasNoCommandTimeout()
    {
        using var context = new PosDbContext(PosDbContextFactory.CreateOptions(_connectionString));

        Assert.Equal(0, context.Database.GetCommandTimeout());
    }

    [Fact]
    public async Task IndexCleanup_OnBrokenConnection_DoesNotThrow()
    {
        await using var victim = new NpgsqlConnection(_connectionString);
        await victim.OpenAsync();
        await using (var pidCmd = new NpgsqlCommand("SELECT pg_backend_pid()", victim))
        {
            var pid = (int)(await pidCmd.ExecuteScalarAsync())!;
            await using var killer = new NpgsqlConnection(_connectionString);
            await killer.OpenAsync();
            await using var kill = new NpgsqlCommand($"SELECT pg_terminate_backend({pid})", killer);
            await kill.ExecuteScalarAsync();
        }

        var ok = await PaymentIdIndexes.TryCleanupAsync(victim, "RESET lock_timeout", logger: null);

        Assert.False(ok);
    }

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
    // withItems: false when the schema is migrated to before later EcommerceOrderItems columns (e.g. QuantityRestored).
    private async Task<Guid> SeedOrderWithRowAsync(string? providerReference, PaymentStatus status, bool withItems = true)
    {
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        var rowId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var paid = status == PaymentStatus.Paid;

        // Pre-#1036 intermediate schemas (e.g. before AddProviderPaymentIdUniqueIndex) lack
        // PaymentTransactions.StoreId; EF's current model always maps it, so seed the payment
        // row via SQL when the column is absent.
        await using (var probe = await OpenAsync())
        {
            if (!await ColumnExistsAsync(probe, "PaymentTransactions", "StoreId"))
            {
                var order = new EcommerceOrder(orderId, StoreId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null, FulfillmentMethod.Pickup,
                    null, null, null, null, null, null, 30m, 0m, 30m, now,
                    paid ? EcommerceOrderStatus.Paid : EcommerceOrderStatus.PendingPayment, status, paid ? now : null, now)
                {
                    Items = withItems
                        ?
                        [
                            new EcommerceOrderItem(Guid.NewGuid(), ProductA, "A", "", 10m, 1m, 0m, 10m, 0m, 10m),
                            new EcommerceOrderItem(Guid.NewGuid(), ProductB, "B", "", 10m, 2m, 0m, 20m, 0m, 20m),
                        ]
                        : [],
                };
                context.EcommerceOrders.Add(order);
                await context.SaveChangesAsync();

                var prefSql = providerReference is null ? "NULL" : $"'{providerReference.Replace("'", "''")}'";
                var completedSql = paid ? $"'{now:O}'" : "NULL";
                await ExecAsync(probe, $"""
                    INSERT INTO "PaymentTransactions"
                        ("Id", "EcommerceOrderId", "Provider", "ProviderReference", "Amount", "Status", "CreatedAt", "CompletedAt")
                    VALUES
                        ('{rowId}', '{orderId}', 'MercadoPago', {prefSql}, 30, {(int)status}, '{now:O}', {completedSql});
                    """);
                return rowId;
            }
        }

        var full = new EcommerceOrder(orderId, StoreId, Guid.NewGuid(), null!, "Jane", "jane@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 30m, 0m, 30m, now,
            paid ? EcommerceOrderStatus.Paid : EcommerceOrderStatus.PendingPayment, status, paid ? now : null, now)
        {
            Items = withItems
                ?
                [
                    new EcommerceOrderItem(Guid.NewGuid(), ProductA, "A", "", 10m, 1m, 0m, 10m, 0m, 10m),
                    new EcommerceOrderItem(Guid.NewGuid(), ProductB, "B", "", 10m, 2m, 0m, 20m, 0m, 20m),
                ]
                : [],
            PaymentTransactions =
            [
                new PaymentTransaction(rowId, StoreId, "MercadoPago", 30m, status, now, providerReference, null, paid ? now : null),
            ],
        };
        context.EcommerceOrders.Add(full);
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
