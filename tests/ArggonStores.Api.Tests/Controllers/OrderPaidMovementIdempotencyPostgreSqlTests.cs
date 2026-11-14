using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data.Maintenance;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #757 retry and concurrency guard against real PostgreSQL: a reserved storefront order
/// (two lines) that is paid by a replayed webhook, by concurrent webhook approvals, or by a
/// webhook racing the manager's Mark-as-Paid must keep exactly one outbound StockMovement
/// per line (the placement reservation), one sale, and its reserved stock level.
/// Idempotency is app-level (order row lock + committed-status check + guarded reservation
/// consume); no unique index, because sale/reservation rows carry no order key and prod
/// still holds pre-fix duplicates until the #757 backfill runs.
/// </summary>
public class OrderPaidMovementIdempotencyPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderPaidMovementIdempotencyPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("75700000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("75700000-0000-0000-0000-000000000002");
    private static readonly Guid ProductA = Guid.Parse("75700000-0000-0000-0000-000000000003");
    private static readonly Guid ProductB = Guid.Parse("75700000-0000-0000-0000-000000000004");
    private const decimal InitialStock = 1000m;
    private const int Rounds = 5;

    private readonly PostgreSqlDatabaseFixture<OrderPaidMovementIdempotencyPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public OrderPaidMovementIdempotencyPostgreSqlTests(PostgreSqlDatabaseFixture<OrderPaidMovementIdempotencyPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using (var connection = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await connection.OpenAsync();
            await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());
        }

        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Movement Store", "1 Stock St", null, null, null, null, null, null, "movement-757", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Movement" });
        foreach (var (id, code) in new[] { (ProductA, "MOV757A"), (ProductB, "MOV757B") })
        {
            context.Products.Add(new Product(id, code, $"Product {code}", null, UnitType.Unit, 0.10m, CategoryId, now, true));
            context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, id, InitialStock, 1, now));
            context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = id, Price = 50m, UpdatedAt = now });
        }

        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task WebhookReplay_SamePaymentId_ReservedOrder_KeepsOneOutboundMovementPerLine()
    {
        var order = await SeedReservedOrderAsync();

        await ApproveAsync(order.Id, "757001");
        await ApproveAsync(order.Id, "757001");
        await ApproveAsync(order.Id, "757001");

        await AssertSingleMovementPerLineAsync(order, expectedOrdersSoFar: 1);
    }

    [Fact]
    public async Task ConcurrentWebhookApprovals_SamePaymentId_ReservedOrder_KeepOneOutboundMovementPerLine()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var order = await SeedReservedOrderAsync();

            await Task.WhenAll(ApproveAsync(order.Id, $"{round}7571"), ApproveAsync(order.Id, $"{round}7571"));

            await AssertSingleMovementPerLineAsync(order, expectedOrdersSoFar: round + 1);
        }
    }

    [Fact]
    public async Task ConcurrentWebhookApprovals_DifferentPaymentIds_ReservedOrder_KeepOneOutboundMovementPerLine()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var order = await SeedReservedOrderAsync();

            await Task.WhenAll(ApproveAsync(order.Id, $"{round}7572"), ApproveAsync(order.Id, $"{round}7573"));

            await AssertSingleMovementPerLineAsync(order, expectedOrdersSoFar: round + 1);
        }
    }

    [Fact]
    public async Task WebhookRacingManagerMarkPaid_ReservedOrder_KeepsOneOutboundMovementPerLine()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var order = await SeedReservedOrderAsync();

            await Task.WhenAll(ApproveAsync(order.Id, $"{round}7574"), MarkPaidAsync(order.Id));

            await AssertSingleMovementPerLineAsync(order, expectedOrdersSoFar: round + 1);
        }
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private async Task ApproveAsync(Guid orderId, string paymentId)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            try
            {
                await Task.Yield();
                await scope.ServiceProvider.GetRequiredService<IOrderService>()
                    .UpdatePaymentStatusAsync(orderId, paymentId, nameof(PaymentStatus.Paid), "approved");
                return;
            }
            catch (OrderConcurrencyException) when (attempt < 3)
            {
            }
        }
    }

    private async Task MarkPaidAsync(Guid orderId)
    {
        using var scope = _factory.Services.CreateScope();
        try
        {
            await Task.Yield();
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Paid), null, StoreId);
        }
        catch (OrderConcurrencyException)
        {
            // Lost the race to the webhook: the order is already Paid; nothing of ours persisted.
        }
        catch (DomainValidationException)
        {
            // Webhook committed first and Paid -> Paid is rejected: also a clean loss.
        }
    }

    /// <summary>Reserved order with two lines, stock already deducted and its placement movements written, as CreateOrderAsync leaves it.</summary>
    private async Task<EcommerceOrder> SeedReservedOrderAsync()
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), $"tok757-{Guid.NewGuid():N}", "Movement Customer", "movement@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 150m, 15m, 165m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), ProductA, "Product MOV757A", "", 50m, 1m, 0.10m, 50m, 5m, 55m),
                new EcommerceOrderItem(Guid.NewGuid(), ProductB, "Product MOV757B", "", 50m, 2m, 0.10m, 100m, 10m, 110m),
            ],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), StoreId, "MercadoPago", 165m, PaymentStatus.Pending, now, "pref-757", null, null)],
        };
        order.MarkStockReserved();
        context.EcommerceOrders.Add(order);

        foreach (var item in order.Items)
        {
            var inventory = await context.StoreInventories.SingleAsync(si => si.StoreId == StoreId && si.ProductId == item.ProductId);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"StoreInventories\" SET \"Stock\" = \"Stock\" - {item.Quantity} WHERE \"Id\" = {inventory.Id}");
            context.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = item.ProductId,
                StoreId = StoreId,
                Quantity = item.Quantity,
                Type = MovementType.Outbound,
                CreatedAt = now,
                Notes = $"Order {order.OrderToken} reserved",
            });
        }

        await context.SaveChangesAsync();
        return order;
    }

    private async Task AssertSingleMovementPerLineAsync(EcommerceOrder seeded, int expectedOrdersSoFar)
    {
        await using var db = _fixture.CreateContext();
        var stored = await db.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == seeded.Id);
        Assert.Equal(EcommerceOrderStatus.Paid, stored.Status);
        Assert.Equal(1, await db.Sales.CountAsync(s => s.OrderId == seeded.Id));
        Assert.False(stored.StockReserved);

        var movements = await db.StockMovements.AsNoTracking()
            .Where(sm => sm.Notes != null && sm.Notes.Contains(seeded.OrderToken!))
            .ToListAsync();
        foreach (var item in seeded.Items)
        {
            var row = Assert.Single(movements, m => m.ProductId == item.ProductId);
            Assert.Equal(MovementType.Outbound, row.Type);
            Assert.Equal(item.Quantity, row.Quantity);
            Assert.Equal($"Order {seeded.OrderToken} reserved", row.Notes);
        }

        // Stock reflects every order's reservation exactly once (no second deduction on Paid).
        var stockA = (await db.StoreInventories.AsNoTracking().SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductA)).Stock;
        var stockB = (await db.StoreInventories.AsNoTracking().SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductB)).Stock;
        Assert.Equal(InitialStock - (1m * expectedOrdersSoFar), stockA);
        Assert.Equal(InitialStock - (2m * expectedOrdersSoFar), stockB);
    }
}
