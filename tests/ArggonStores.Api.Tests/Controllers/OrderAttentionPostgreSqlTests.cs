using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #758 real-Postgres ACs: a cancel followed by late approvals racing each other ends
/// Cancelled + RefundRequired and shows in the "Necesita atención" filter; a status change
/// committed between the load and the FOR UPDATE lock makes the flag write a 409
/// (<see cref="OrderConcurrencyException"/>) with no partial write; resolve is store-scoped.
/// </summary>
public class OrderAttentionPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderAttentionPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("75800000-0000-0000-0000-000000000001");
    private static readonly Guid OtherStoreId = Guid.Parse("75800000-0000-0000-0000-000000000009");
    private static readonly Guid CategoryId = Guid.Parse("75800000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("75800000-0000-0000-0000-000000000003");
    private static readonly Guid ManagerUserId = Guid.Parse("75800000-0000-0000-0000-000000000004");
    private const int Rounds = 5;

    private readonly PostgreSqlDatabaseFixture<OrderAttentionPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public OrderAttentionPostgreSqlTests(PostgreSqlDatabaseFixture<OrderAttentionPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Attention Store", "1 Flag St", null, null, null, null, null, null, "attention-758", now));
        context.Stores.Add(new Store(OtherStoreId, "Other Store", "2 Flag St", null, null, null, null, null, null, "attention-758-b", now));
        // AttentionResolvedBy is an FK to Users (FK_EcommerceOrders_Users_AttentionResolvedBy);
        // in production it is the staff JWT's UserId claim, i.e. a real Users.Id.
        context.Users.Add(new User
        {
            Id = ManagerUserId,
            Username = "manager-attention-758",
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
    public async Task CancelThenRacingLateApprovals_EndsCancelledRefundRequired_AndShowsInFilter()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var orderId = await SeedOrderAsync(StoreId);

            using (var scope = _factory.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<IOrderService>()
                    .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, StoreId);
            }

            await Task.WhenAll(LateApproveAsync(orderId, $"{round}7581"), LateApproveAsync(orderId, $"{round}7582"));

            await using var context = _fixture.CreateContext();
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
            Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
            Assert.True(order.NeedsAttention);
            Assert.Equal(0, await context.Sales.CountAsync(s => s.OrderId == orderId));
            var paid = await context.PaymentTransactions.AsNoTracking()
                .Where(t => t.EcommerceOrderId == orderId && t.Status == PaymentStatus.Paid)
                .Select(t => t.ProviderPaymentId)
                .OrderBy(id => id)
                .ToListAsync();
            Assert.Equal(new[] { $"{round}7581", $"{round}7582" }, paid);

            using var listScope = _factory.Services.CreateScope();
            var service = listScope.ServiceProvider.GetRequiredService<IOrderService>();
            var page = await service.GetNeedsAttentionOrdersAsync(1, 50, StoreId);
            var listed = Assert.Single(page.Items, o => o.Id == orderId);
            Assert.Equal("RefundRequired", listed.AttentionReason);
            Assert.Equal(2, listed.Payments.Count(p => p.Status == nameof(PaymentStatus.Paid)));
            Assert.Equal(round + 1, await service.CountNeedsAttentionAsync(StoreId));
            Assert.Equal(0, await service.CountNeedsAttentionAsync(OtherStoreId));
        }
    }

    [Fact]
    public async Task StatusChangeCommittedBeforeFlagLock_Returns409_NoPartialWrite()
    {
        var orderId = await SeedOrderAsync(StoreId, EcommerceOrderStatus.Cancelled);
        var connectionString = _fixture.ConnectionString;
        using var racing = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<IOrderRepository>(sp => new StatusChangeBeforeLockOrderRepository(
                sp.GetRequiredService<PosDbContext>(), connectionString))));

        using (var scope = racing.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
            await Assert.ThrowsAsync<OrderConcurrencyException>(
                () => service.UpdatePaymentStatusAsync(orderId, "758900", nameof(PaymentStatus.Paid), "approved"));
        }

        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        Assert.Null(order.AttentionRaisedAt);
        Assert.False(await context.PaymentTransactions.AnyAsync(t => t.EcommerceOrderId == orderId && t.ProviderPaymentId != null));
    }

    [Fact]
    public async Task Resolve_IsStoreScoped_SetsResolvedAtBy_LeavesFilter()
    {
        var orderId = await SeedOrderAsync(StoreId);
        var raisedAt = await RaiseAsync(orderId, OrderAttentionReason.PartialRefund);

        var manager = ManagerUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
            await Assert.ThrowsAsync<OrderNotFoundException>(() => service.ResolveAttentionAsync(orderId, OtherStoreId, manager, OrderAttentionReason.PartialRefund, raisedAt));
            var dto = await service.ResolveAttentionAsync(orderId, StoreId, manager, OrderAttentionReason.PartialRefund, raisedAt);
            Assert.False(dto.NeedsAttention);
            Assert.Equal(0, await service.CountNeedsAttentionAsync(StoreId));
            Assert.Empty((await service.GetNeedsAttentionOrdersAsync(1, 50, StoreId)).Items);
        }

        await using var check = _fixture.CreateContext();
        var stored = await check.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        Assert.Equal(manager, stored.AttentionResolvedBy);
        Assert.NotNull(stored.AttentionResolvedAt);
        Assert.Equal(OrderAttentionReason.PartialRefund, stored.AttentionReason);
    }

    [Fact]
    public async Task Resolve_ReasonSwappedAfterDisplay_Returns409_NewFlagStaysActive()
    {
        // #790 P2-1 on real Postgres: the Manager read InMediation from the list; a webhook then
        // escalated it to DoubleCharge (committed) before the resolve ran under the lock.
        var orderId = await SeedOrderAsync(StoreId, EcommerceOrderStatus.Paid);
        await RaiseAsync(orderId, OrderAttentionReason.InMediation);

        DateTimeOffset seenAt;
        string seenReason;
        using (var scope = _factory.Services.CreateScope())
        {
            var listed = Assert.Single((await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .GetNeedsAttentionOrdersAsync(1, 20, StoreId)).Items);
            seenReason = listed.AttentionReason!;
            seenAt = listed.AttentionRaisedAt!.Value;
        }

        await Task.Delay(5);
        await RaiseAsync(orderId, OrderAttentionReason.DoubleCharge);

        using (var scope = _factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
            await Assert.ThrowsAsync<OrderConcurrencyException>(() => service.ResolveAttentionAsync(
                orderId, StoreId, ManagerUserId, Enum.Parse<OrderAttentionReason>(seenReason), seenAt));
            Assert.Equal(1, await service.CountNeedsAttentionAsync(StoreId));
        }

        await using var context = _fixture.CreateContext();
        var stored = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        Assert.Equal(OrderAttentionReason.DoubleCharge, stored.AttentionReason);
        Assert.Null(stored.AttentionResolvedAt);
        Assert.Null(stored.AttentionResolvedBy);
    }

    [Fact]
    public async Task Resolve_RoundTripsStoredRaisedAt_Succeeds()
    {
        // The value the staff DTO exposes (Postgres microseconds) is accepted as-is.
        var orderId = await SeedOrderAsync(StoreId, EcommerceOrderStatus.Paid);
        await RaiseAsync(orderId, OrderAttentionReason.DoubleCharge);
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var listed = Assert.Single((await service.GetNeedsAttentionOrdersAsync(1, 20, StoreId)).Items);

        var dto = await service.ResolveAttentionAsync(orderId, StoreId, ManagerUserId, OrderAttentionReason.DoubleCharge, listed.AttentionRaisedAt!.Value);

        Assert.False(dto.NeedsAttention);
    }

    [Theory]
    [InlineData(-1, -1, 1, 20)]
    [InlineData(0, 0, 1, 20)]
    [InlineData(int.MaxValue, int.MaxValue, 10_000, 100)]
    [InlineData(1, 100_000, 1, 100)]
    public async Task Paging_IsClamped_OnEveryOrderList(int page, int pageSize, int expectedPage, int expectedPageSize)
    {
        // #790 P3-2: no negative LIMIT (500) and no unbounded page, at OrderRepository :98/:119/:177.
        var customerId = await SeedCustomerAsync();
        for (var i = 0; i < 105; i++)
        {
            var id = await SeedOrderAsync(StoreId, EcommerceOrderStatus.Paid, customerId);
            if (i < 102)
            {
                await RaiseAsync(id, OrderAttentionReason.DoubleCharge);
            }
        }

        using var scope = _factory.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var expectedItems = expectedPage == 1 ? expectedPageSize : 0;

        var (orders, _) = await repo.GetOrdersPaginatedAsync(null, page, pageSize, StoreId);
        var (byCustomer, _) = await repo.GetByCustomerPaginatedAsync(customerId, page, pageSize);
        var (flagged, flaggedTotal) = await repo.GetNeedsAttentionPaginatedAsync(page, pageSize, StoreId);
        Assert.Equal(expectedItems, orders.Count);
        Assert.Equal(expectedItems, byCustomer.Count);
        Assert.Equal(Math.Min(expectedItems, 102), flagged.Count);
        Assert.Equal(102, flaggedTotal);

        var response = await service.GetNeedsAttentionOrdersAsync(page, pageSize, StoreId);
        Assert.Equal(expectedPage, response.Page);
        Assert.Equal(expectedPageSize, response.PageSize);
        var all = await service.GetOrdersAsync(null, page, pageSize, StoreId);
        Assert.Equal(expectedPage, all.Page);
        Assert.Equal(expectedPageSize, all.PageSize);
    }

    private async Task<DateTimeOffset> RaiseAsync(Guid orderId, OrderAttentionReason reason)
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.SingleAsync(o => o.Id == orderId);
        Assert.True(order.RaiseAttention(reason, DateTime.UtcNow));
        await context.SaveChangesAsync();
        await using var check = _fixture.CreateContext();
        var raised = (await check.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId)).AttentionRaisedAt!.Value;
        return new DateTimeOffset(DateTime.SpecifyKind(raised, DateTimeKind.Utc));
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

    /// <summary>
    /// Seeds a real shopper row: EcommerceOrders.CustomerId has an FK to Customers (23503 otherwise).
    /// Customers are global accounts (orders carry the store), as in CustomerCheckoutProfileTests.
    /// </summary>
    private async Task<Guid> SeedCustomerAsync()
    {
        await using var context = _fixture.CreateContext();
        var customer = new Customer(Guid.NewGuid(), $"paging_{Guid.NewGuid():N}@test.com", "not-a-real-hash", "Paging Customer");
        context.Customers.Add(customer);
        await context.SaveChangesAsync();
        return customer.Id;
    }

    private async Task<Guid> SeedOrderAsync(Guid storeId, EcommerceOrderStatus status = EcommerceOrderStatus.PendingPayment, Guid? customerId = null)
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), storeId, Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Flag Customer", "flag@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 50m, 5m, 55m, now, status, PaymentStatus.Pending, null, now)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Attention Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), storeId, "MercadoPago", 55m, PaymentStatus.Pending, now, "pref-758", null, null)],
        };
        if (customerId is { } customer)
        {
            order.SetCustomer(customer);
        }

        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();
        return order.Id;
    }

    /// <summary>
    /// Commits a status change (Cancelled → Paid) on a separate connection right before the
    /// first row lock, i.e. after the service loaded the Cancelled order.
    /// </summary>
    private sealed class StatusChangeBeforeLockOrderRepository(PosDbContext context, string connectionString)
        : OrderRepository(context)
    {
        private bool _changed;

        public override async Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
        {
            if (!_changed)
            {
                _changed = true;
                var options = new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(connectionString).Options;
                await using var other = new PosDbContext(options);
                await other.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE \"EcommerceOrders\" SET \"Status\" = {(int)EcommerceOrderStatus.Paid} WHERE \"Id\" = {orderId}",
                    cancellationToken);
            }

            return await base.LockStatusForUpdateAsync(orderId, storeId, cancellationToken);
        }
    }
}
