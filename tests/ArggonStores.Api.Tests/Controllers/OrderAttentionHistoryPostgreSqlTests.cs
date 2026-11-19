using ArggonStores.Shared.Products;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #783 real-Postgres ACs for the append-only OrderAttentionHistory table: a row for every
/// raise that sets or overwrites the reason and for every resolve, written in the order's
/// transaction; UPDATE and DELETE are rejected by the trigger (also for the table owner);
/// an order with history can't be hard-deleted; StoreId must match the order's store; the
/// read is store-scoped and only fills ResolvedBy for store admins.
/// </summary>
public class OrderAttentionHistoryPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderAttentionHistoryPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("78300000-0000-0000-0000-000000000001");
    private static readonly Guid OtherStoreId = Guid.Parse("78300000-0000-0000-0000-000000000009");
    private static readonly Guid CategoryId = Guid.Parse("78300000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("78300000-0000-0000-0000-000000000003");
    private static readonly Guid ManagerUserId = Guid.Parse("78300000-0000-0000-0000-000000000004");

    private readonly PostgreSqlDatabaseFixture<OrderAttentionHistoryPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public OrderAttentionHistoryPostgreSqlTests(PostgreSqlDatabaseFixture<OrderAttentionHistoryPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Attention Store", "1 Flag St", null, null, null, null, null, null, "history-783", now));
        context.Stores.Add(new Store(OtherStoreId, "Other Store", "2 Flag St", null, null, null, null, null, null, "history-783-b", now));
        // AttentionResolvedBy is an FK to Users (FK_EcommerceOrders_Users_AttentionResolvedBy);
        // in production it is the staff JWT's UserId claim, i.e. a real Users.Id.
        context.Users.Add(new User
        {
            Id = ManagerUserId,
            Username = "manager-history-783",
            PasswordHash = "not-used",
            FullName = "Manager Attention",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now,
        });
        context.Categories.Add(new Category { Id = CategoryId, Name = "Attention" });
        context.Products.Add(new Product(ProductId, "ATTN758", "Attention Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 1000m, 1, now));
        context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductId, Price = 50m, UpdatedAt = now });
        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task RaiseResolveReRaise_WritesOneRowEach_InOrder()
    {
        var orderId = await SeedOrderAsync(StoreId);
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, StoreId);
        }

        await LateApproveAsync(orderId, "7831");

        DateTimeOffset raisedAt;
        await using (var check = _fixture.CreateContext())
        {
            var order = await check.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            raisedAt = new DateTimeOffset(DateTime.SpecifyKind(order.AttentionRaisedAt!.Value, DateTimeKind.Utc));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .ResolveAttentionAsync(orderId, StoreId, ManagerUserId, OrderAttentionReason.RefundRequired, raisedAt);
            // An idempotent repeat resolve writes nothing.
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .ResolveAttentionAsync(orderId, StoreId, ManagerUserId, OrderAttentionReason.RefundRequired, raisedAt);
        }

        // A later approval re-raises the (resolved) flag: a new Raised row.
        await LateApproveAsync(orderId, "7832");

        await using var context = _fixture.CreateContext();
        var rows = await context.OrderAttentionHistory.AsNoTracking()
            .Where(h => h.OrderId == orderId)
            .OrderBy(h => h.CreatedAt)
            .ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.Equal(StoreId, r.StoreId));
        Assert.All(rows, r => Assert.Equal(OrderAttentionReason.RefundRequired, r.Reason));
        Assert.Equal(
            new[] { OrderAttentionEvent.Raised, OrderAttentionEvent.Resolved, OrderAttentionEvent.Raised },
            rows.Select(r => r.Event));
        Assert.Equal("7831", rows[0].ProviderPaymentId);
        Assert.Null(rows[0].ResolvedBy);
        Assert.Equal(ManagerUserId, rows[1].ResolvedBy);
        Assert.Null(rows[1].ProviderPaymentId);
        Assert.Equal("7832", rows[2].ProviderPaymentId);

        using var readScope = _factory.Services.CreateScope();
        var service = readScope.ServiceProvider.GetRequiredService<IOrderService>();
        var admin = await service.GetAttentionHistoryAsync(orderId, StoreId, includeAdminFields: true);
        Assert.NotNull(admin);
        // Newest first.
        Assert.Equal(new[] { "Raised", "Resolved", "Raised" }, admin.Select(e => e.Event));
        Assert.Equal(new[] { "7832", null, "7831" }, admin.Select(e => e.PaymentId));
        Assert.Equal(ManagerUserId, admin[1].ResolvedByUserId);
        Assert.Equal("Manager Attention", admin[1].ResolvedByName);

        var staff = await service.GetAttentionHistoryAsync(orderId, StoreId, includeAdminFields: false);
        Assert.NotNull(staff);
        Assert.Equal(3, staff.Count);
        Assert.All(staff, e => Assert.Null(e.ResolvedByUserId));
        Assert.All(staff, e => Assert.Null(e.ResolvedByName));
        Assert.All(staff, e => Assert.Null(e.PaymentId));

        Assert.Null(await service.GetAttentionHistoryAsync(orderId, OtherStoreId, includeAdminFields: true));
    }

    [Fact]
    public async Task Read_MoreThanLimitRows_ReturnsLatestLimit_NewestFirst()
    {
        // #851 (Reviewer note): 205 rows, one second apart; the read returns the newest 200.
        var orderId = await SeedOrderAsync(StoreId);
        var total = OrderService.AttentionHistoryLimit + 5;
        var start = DateTime.UtcNow.AddHours(-1);
        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            for (var i = 0; i < total; i++)
            {
                context.OrderAttentionHistory.Add(OrderAttentionHistory.Raised(order, OrderAttentionReason.DoubleCharge, $"p{i}", start.AddSeconds(i)));
            }

            await context.SaveChangesAsync();
        }

        using var scope = _factory.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IOrderService>()
            .GetAttentionHistoryAsync(orderId, StoreId, includeAdminFields: true);

        Assert.NotNull(rows);
        Assert.Equal(OrderAttentionHistoryDto.Limit, rows.Count);
        Assert.Equal(
            Enumerable.Range(0, OrderService.AttentionHistoryLimit).Select(i => $"p{total - 1 - i}"),
            rows.Select(r => r.PaymentId));
        Assert.True(rows.Zip(rows.Skip(1)).All(p => p.First.At > p.Second.At));
    }

    [Fact]
    public async Task UpdateAndDelete_AreRejectedByTrigger()
    {
        var orderId = await SeedOrderAsync(StoreId);
        var rowId = await InsertRaisedAsync(orderId);

        await using var context = _fixture.CreateContext();
        var update = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"OrderAttentionHistory\" SET \"Reason\" = {(int)OrderAttentionReason.Refunded} WHERE \"Id\" = {rowId}"));
        Assert.Contains("append-only", update.MessageText);

        var delete = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM \"OrderAttentionHistory\" WHERE \"Id\" = {rowId}"));
        Assert.Contains("append-only", delete.MessageText);

        var row = await context.OrderAttentionHistory.AsNoTracking().SingleAsync(h => h.Id == rowId);
        Assert.Equal(OrderAttentionReason.DoubleCharge, row.Reason);
    }

    [Fact]
    public async Task OrderWithHistory_CannotBeHardDeleted()
    {
        var orderId = await SeedOrderAsync(StoreId);
        await InsertRaisedAsync(orderId);

        await using var context = _fixture.CreateContext();
        var ex = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM \"EcommerceOrders\" WHERE \"Id\" = {orderId}"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
        Assert.Equal(1, await context.OrderAttentionHistory.CountAsync(h => h.OrderId == orderId));
    }

    [Fact]
    public async Task Insert_WithAnotherStoresId_IsRejected()
    {
        var orderId = await SeedOrderAsync(StoreId);

        await using var context = _fixture.CreateContext();
        var ex = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "OrderAttentionHistory" ("Id", "StoreId", "OrderId", "Event", "Reason", "CreatedAt")
            VALUES ({Guid.NewGuid()}, {OtherStoreId}, {orderId}, 1, {(int)OrderAttentionReason.DoubleCharge}, now())
            """));
        Assert.Contains("store", ex.MessageText);
    }

    [Fact]
    public async Task Migration_DownThenUp_IsReversible()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.MigrateAsync("20261023184432_AddCatalogOwnership");
        Assert.False(await ScalarAsync(context, "SELECT to_regclass('\"OrderAttentionHistory\"') IS NOT NULL"));
        Assert.False(await ScalarAsync(context, "SELECT EXISTS (SELECT 1 FROM pg_proc WHERE proname = 'OrderAttentionHistory_guard')"));

        await context.Database.MigrateAsync();
        Assert.True(await ScalarAsync(context, "SELECT to_regclass('\"OrderAttentionHistory\"') IS NOT NULL"));
        Assert.True(await ScalarAsync(context, "SELECT EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'trg_OrderAttentionHistory_append_only')"));
    }

    private static async Task<bool> ScalarAsync(Microsoft.EntityFrameworkCore.DbContext context, string sql)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private async Task<Guid> InsertRaisedAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        var entry = OrderAttentionHistory.Raised(order, OrderAttentionReason.DoubleCharge, "7839", DateTime.UtcNow);
        context.OrderAttentionHistory.Add(entry);
        await context.SaveChangesAsync();
        return entry.Id;
    }

    private async Task LateApproveAsync(Guid orderId, string paymentId)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            try
            {
                await Task.Yield();
                await orders.UpdatePaymentStatusAsync(orderId, paymentId, nameof(PaymentStatus.Paid), "approved");
                return;
            }
            catch (PaymentAfterCancellationException)
            {
                // Expected: the order stays Cancelled and is flagged RefundRequired.
                return;
            }
            catch (OrderConcurrencyException) when (attempt < 3)
            {
            }
        }
    }

    private async Task<Guid> SeedOrderAsync(Guid storeId, EcommerceOrderStatus status = EcommerceOrderStatus.PendingPayment)
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), storeId, Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Flag Customer", "flag@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 50m, 5m, 55m, now, status, PaymentStatus.Pending, null, now)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Attention Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), storeId, "MercadoPago", 55m, PaymentStatus.Pending, now, "pref-758", null, null)],
        };
        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();
        return order.Id;
    }
}
