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
    private const int Rounds = 5;

    private readonly PostgreSqlDatabaseFixture<OrderAttentionPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public OrderAttentionPostgreSqlTests(PostgreSqlDatabaseFixture<OrderAttentionPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Attention Store", "1 Flag St", null, null, null, null, null, null, "attention-758", now));
        context.Stores.Add(new Store(OtherStoreId, "Other Store", "2 Flag St", null, null, null, null, null, null, "attention-758-b", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Attention" });
        context.Products.Add(new Product(ProductId, "ATTN758", "Attention Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 1000m, 1, now));
        context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductId, Price = 50m, UpdatedAt = now });
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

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
        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.SingleAsync(o => o.Id == orderId);
            order.RaiseAttention(OrderAttentionReason.PartialRefund, DateTime.UtcNow);
            await context.SaveChangesAsync();
        }

        var manager = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
            await Assert.ThrowsAsync<OrderNotFoundException>(() => service.ResolveAttentionAsync(orderId, OtherStoreId, manager));
            var dto = await service.ResolveAttentionAsync(orderId, StoreId, manager);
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
        var order = new EcommerceOrder(Guid.NewGuid(), storeId, Guid.NewGuid(), null!, "Flag Customer", "flag@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 50m, 5m, 55m, now, status, PaymentStatus.Pending, null, now)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Attention Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), "MercadoPago", 55m, PaymentStatus.Pending, now, "pref-758", null, null)],
        };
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

        public override async Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, CancellationToken cancellationToken = default)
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

            return await base.LockStatusForUpdateAsync(orderId, cancellationToken);
        }
    }
}
