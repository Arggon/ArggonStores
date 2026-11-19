using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data.Maintenance;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #749 option B against real PostgreSQL: resolving PartialRefund with merchant-picked
/// line quantities restores exactly those amounts via the per-line QuantityRestored ledger;
/// resolving without picks restores nothing; a later full refund restores only the remainder.
/// </summary>
public class PartialRefundStockRestorePostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<PartialRefundStockRestorePostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("74920000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("74920000-0000-0000-0000-000000000002");
    private static readonly Guid ProductA = Guid.Parse("74920000-0000-0000-0000-000000000003");
    private static readonly Guid ProductB = Guid.Parse("74920000-0000-0000-0000-000000000004");
    private static readonly Guid ManagerId = Guid.Parse("74920000-0000-0000-0000-000000000005");
    private const decimal InitialStock = 1000m;

    private readonly PostgreSqlDatabaseFixture<PartialRefundStockRestorePostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public PartialRefundStockRestorePostgreSqlTests(PostgreSqlDatabaseFixture<PartialRefundStockRestorePostgreSqlTests> fixture)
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
        context.Stores.Add(new Store(StoreId, "Partial Refund Store", "1 Partial St", null, null, null, null, null, null, "partial-749", now));
        context.Users.Add(new User
        {
            Id = ManagerId,
            Username = "manager-partial-749",
            PasswordHash = "not-used",
            FullName = "Manager Partial",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now,
        });
        context.Categories.Add(new Category { Id = CategoryId, Name = "Partial" });
        foreach (var (id, barcode, name, price) in new[]
        {
            (ProductA, "PARTA749", "Prod A", 20m),
            (ProductB, "PARTB749", "Prod B", 20m),
        })
        {
            context.Products.Add(new Product(id, barcode, name, null, UnitType.Unit, 0.10m, CategoryId, now, true));
            context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, id, InitialStock, 1, now));
            context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = id, Price = price, UpdatedAt = now });
        }

        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;


    [Fact]
    public async Task ResolvePartialRefund_WithoutPicks_ClearsFlag_NoStockChange()
    {
        var (orderId, raisedAt, itemA, _) = await SeedPartialRefundOrderAsync("8401");
        var stockBefore = await StockAsync(ProductA);

        await ResolveAsync(orderId, raisedAt, stockRestores: null);

        var order = await LoadOrderAsync(orderId);
        Assert.False(order.NeedsAttention);
        Assert.Equal(OrderAttentionReason.PartialRefund, order.AttentionReason);
        Assert.NotNull(order.AttentionResolvedAt);
        Assert.Equal(ManagerId, order.AttentionResolvedBy);
        Assert.Equal(stockBefore, await StockAsync(ProductA));
        Assert.Empty(await PartialMovementsAsync(orderId));
        Assert.Equal(0m, await QuantityRestoredAsync(itemA));
    }

    [Fact]
    public async Task ResolvePartialRefund_WithPicks_RestoresExactQty_AndRecordsLedger()
    {
        var (orderId, raisedAt, itemA, itemB) = await SeedPartialRefundOrderAsync("8402");

        await ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
            new PartialRefundStockRestoreLine { OrderItemId = itemB, Quantity = 2m },
        ]);

        Assert.Equal(InitialStock - 3m + 1m, await StockAsync(ProductA)); // sold 3 of A, restored 1
        Assert.Equal(InitialStock - 2m + 2m, await StockAsync(ProductB)); // sold 2 of B, restored 2
        Assert.Equal(1m, await QuantityRestoredAsync(itemA));
        Assert.Equal(2m, await QuantityRestoredAsync(itemB));
        var movements = await PartialMovementsAsync(orderId);
        Assert.Equal(2, movements.Count);
        Assert.All(movements, m => Assert.Equal(StockMovementReason.OrderPartialStockRestore, m.Reason));
        Assert.Equal(1m, Assert.Single(movements, m => m.ProductId == ProductA).Quantity);
        Assert.Equal(2m, Assert.Single(movements, m => m.ProductId == ProductB).Quantity);
    }

    [Fact]
    public async Task ResolvePartialRefund_LineWithoutInventoryRow_FailsClosed_NothingRecorded()
    {
        var (orderId, raisedAt, itemA, itemB) = await SeedPartialRefundOrderAsync("8407");
        await using (var context = _fixture.CreateContext())
        {
            await context.StoreInventories
                .Where(i => i.StoreId == StoreId && i.ProductId == ProductB)
                .ExecuteDeleteAsync();
        }
        var stockABefore = await StockAsync(ProductA);

        await Assert.ThrowsAsync<DomainValidationException>(() => ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
            new PartialRefundStockRestoreLine { OrderItemId = itemB, Quantity = 2m },
        ]));

        Assert.True((await LoadOrderAsync(orderId)).NeedsAttention);
        Assert.Equal(stockABefore, await StockAsync(ProductA));
        Assert.Equal(0m, await QuantityRestoredAsync(itemA));
        Assert.Equal(0m, await QuantityRestoredAsync(itemB));
        Assert.Empty(await PartialMovementsAsync(orderId));
    }

    [Fact]
    public async Task ResolvePartialRefund_DuplicateLine_Rejected()
    {
        var (orderId, raisedAt, itemA, _) = await SeedPartialRefundOrderAsync("8408");

        await Assert.ThrowsAsync<DomainValidationException>(() => ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
        ]));

        Assert.Equal(0m, await QuantityRestoredAsync(itemA));
        Assert.Empty(await PartialMovementsAsync(orderId));
    }

    [Fact]
    public async Task ResolvePartialRefund_ForeignLine_Rejected()
    {
        var (orderId, raisedAt, _, _) = await SeedPartialRefundOrderAsync("8409");
        var (_, _, otherItem, _) = await SeedPartialRefundOrderAsync("8410");

        await Assert.ThrowsAsync<DomainValidationException>(() => ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = otherItem, Quantity = 1m },
        ]));

        Assert.Equal(0m, await QuantityRestoredAsync(otherItem));
        Assert.Empty(await PartialMovementsAsync(orderId));
    }

    [Fact]
    public async Task ResolvePartialRefund_AfterStockFullyRestored_Rejected()
    {
        var (orderId, raisedAt, itemA, _) = await SeedPartialRefundOrderAsync("8411");
        await using (var context = _fixture.CreateContext())
        {
            await context.EcommerceOrders
                .Where(o => o.Id == orderId)
                .ExecuteUpdateAsync(u => u.SetProperty(o => o.StockRestoredAt, DateTime.UtcNow));
        }
        var stockBefore = await StockAsync(ProductA);

        await Assert.ThrowsAsync<DomainValidationException>(() => ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
        ]));

        Assert.Equal(stockBefore, await StockAsync(ProductA));
        Assert.Empty(await PartialMovementsAsync(orderId));
    }

    [Fact]
    public async Task ResolvePartialRefund_OverRestore_Throws_AndLeavesStock()
    {
        var (orderId, raisedAt, itemA, _) = await SeedPartialRefundOrderAsync("8403");
        var stockBefore = await StockAsync(ProductA);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 99m },
        ]));
        Assert.Contains("reponer", ex.Message, StringComparison.OrdinalIgnoreCase);

        var order = await LoadOrderAsync(orderId);
        Assert.True(order.NeedsAttention);
        Assert.Equal(stockBefore, await StockAsync(ProductA));
        Assert.Equal(0m, await QuantityRestoredAsync(itemA));
        Assert.Empty(await PartialMovementsAsync(orderId));
    }

    [Fact]
    public async Task SeveralPartialResolves_ThenFullRefund_RestoresOnlyRemainder()
    {
        var (orderId, raisedAt, itemA, itemB) = await SeedPartialRefundOrderAsync("8404");

        await ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
        ]);
        Assert.Equal(1m, await QuantityRestoredAsync(itemA));
        Assert.Equal(0m, await QuantityRestoredAsync(itemB));

        // Raise another PartialRefund (e.g. a second MP partial) and restore more.
        DateTimeOffset raisedAt2;
        using (var scope = _factory.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            // Re-raise via ApplyPaymentReversal would need a new amount; raise through domain by
            // a second PartialRefund on the same payment after the flag was cleared.
            await ReverseAsync(orderId, "8404", PaymentReversal.PartialRefund, "approved", 40m);
            var flagged = await LoadOrderAsync(orderId);
            Assert.True(flagged.NeedsAttention);
            Assert.Equal(OrderAttentionReason.PartialRefund, flagged.AttentionReason);
            raisedAt2 = flagged.AttentionRaisedAt!.Value;
        }

        await ResolveAsync(orderId, raisedAt2, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 1m },
            new PartialRefundStockRestoreLine { OrderItemId = itemB, Quantity = 1m },
        ]);
        Assert.Equal(2m, await QuantityRestoredAsync(itemA));
        Assert.Equal(1m, await QuantityRestoredAsync(itemB));
        Assert.Equal(3, (await PartialMovementsAsync(orderId)).Count);

        var stockABeforeFull = await StockAsync(ProductA);
        var stockBBeforeFull = await StockAsync(ProductB);

        await ReverseAsync(orderId, "8404", PaymentReversal.Refunded, "refunded");

        var order = await LoadOrderAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.NotNull(order.StockRestoredAt);
        Assert.Equal(3m, await QuantityRestoredAsync(itemA));
        Assert.Equal(2m, await QuantityRestoredAsync(itemB));
        // Remaining: A 1, B 1
        Assert.Equal(stockABeforeFull + 1m, await StockAsync(ProductA));
        Assert.Equal(stockBBeforeFull + 1m, await StockAsync(ProductB));
        var full = await FullRestoreMovementsAsync(orderId);
        Assert.Equal(2, full.Count);
        Assert.Equal(1m, Assert.Single(full, m => m.ProductId == ProductA).Quantity);
        Assert.Equal(1m, Assert.Single(full, m => m.ProductId == ProductB).Quantity);
    }

    [Fact]
    public async Task ResolvePartialRefund_RetryAfterSuccess_IsIdempotentNoOp()
    {
        var (orderId, raisedAt, itemA, _) = await SeedPartialRefundOrderAsync("8405");
        await ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 2m },
        ]);
        var stockAfter = await StockAsync(ProductA);
        var restoredAfter = await QuantityRestoredAsync(itemA);
        var movementsAfter = (await PartialMovementsAsync(orderId)).Count;

        // Same flag already resolved: 200 no-op (no second restore).
        await ResolveAsync(orderId, raisedAt, [
            new PartialRefundStockRestoreLine { OrderItemId = itemA, Quantity = 2m },
        ]);

        Assert.Equal(stockAfter, await StockAsync(ProductA));
        Assert.Equal(restoredAfter, await QuantityRestoredAsync(itemA));
        Assert.Equal(movementsAfter, (await PartialMovementsAsync(orderId)).Count);
    }

    [Fact]
    public async Task ResolvePartialRefund_PicksOnOtherReason_Rejected()
    {
        var orderId = await SeedPaidOrderAsync("8406");
        DateTimeOffset raisedAt;
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .ApplyPaymentReversalAsync(orderId, "8406", PaymentReversal.InMediation, "in_mediation", null);
            raisedAt = (await LoadOrderAsync(orderId)).AttentionRaisedAt!.Value;
        }

        var itemId = await FirstItemIdAsync(orderId);
        await Assert.ThrowsAsync<DomainValidationException>(() => ResolveAsync(
            orderId,
            raisedAt,
            [new PartialRefundStockRestoreLine { OrderItemId = itemId, Quantity = 1m }],
            expectedReason: OrderAttentionReason.InMediation));
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private async Task<(Guid OrderId, DateTimeOffset RaisedAt, Guid ItemA, Guid ItemB)> SeedPartialRefundOrderAsync(string paymentId)
    {
        var orderId = await SeedPaidOrderAsync(paymentId);
        await ReverseAsync(orderId, paymentId, PaymentReversal.PartialRefund, "approved", 30m);
        var order = await LoadOrderAsync(orderId);
        Assert.Equal(OrderAttentionReason.PartialRefund, order.AttentionReason);
        Assert.True(order.NeedsAttention);
        var items = await LoadItemsAsync(orderId);
        return (orderId, order.AttentionRaisedAt!.Value, items.Single(i => i.ProductId == ProductA).Id, items.Single(i => i.ProductId == ProductB).Id);
    }

    private async Task<Guid> SeedPaidOrderAsync(string paymentId)
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var itemA = Guid.NewGuid();
        var itemB = Guid.NewGuid();
        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Partial Customer", "partial@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 100m, 10m, 110m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items =
            [
                new EcommerceOrderItem(itemA, ProductA, "Prod A", "", 20m, 3m, 0.10m, 60m, 6m, 66m),
                new EcommerceOrderItem(itemB, ProductB, "Prod B", "", 20m, 2m, 0.10m, 40m, 4m, 44m),
            ],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), StoreId, "MercadoPago", 110m, PaymentStatus.Pending, now, "pref-" + paymentId, null, null)],
        };
        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();

        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrderService>()
            .UpdatePaymentStatusAsync(order.Id, paymentId, nameof(PaymentStatus.Paid), "approved");
        return order.Id;
    }

    private async Task ResolveAsync(
        Guid orderId,
        DateTimeOffset raisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores,
        OrderAttentionReason expectedReason = OrderAttentionReason.PartialRefund)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrderService>()
            .ResolveAttentionAsync(orderId, StoreId, ManagerId, expectedReason, raisedAt, stockRestores);
    }

    private async Task ReverseAsync(Guid orderId, string paymentId, PaymentReversal reversal, string providerStatus, decimal? refundedAmount = null)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrderService>()
            .ApplyPaymentReversalAsync(orderId, paymentId, reversal, providerStatus, refundedAmount);
    }

    private async Task<EcommerceOrder> LoadOrderAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        return await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
    }

    private async Task<List<EcommerceOrderItem>> LoadItemsAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        return await context.EcommerceOrderItems.AsNoTracking().Where(i => i.EcommerceOrderId == orderId).ToListAsync();
    }

    private async Task<Guid> FirstItemIdAsync(Guid orderId)
        => (await LoadItemsAsync(orderId))[0].Id;

    private async Task<decimal> QuantityRestoredAsync(Guid itemId)
    {
        await using var context = _fixture.CreateContext();
        return await context.EcommerceOrderItems.AsNoTracking().Where(i => i.Id == itemId).Select(i => i.QuantityRestored).SingleAsync();
    }

    private async Task<decimal> StockAsync(Guid productId)
    {
        await using var context = _fixture.CreateContext();
        return await context.StoreInventories.AsNoTracking().Where(i => i.StoreId == StoreId && i.ProductId == productId).Select(i => i.Stock).SingleAsync();
    }

    private async Task<List<StockMovement>> PartialMovementsAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        return await context.StockMovements.AsNoTracking()
            .Where(m => m.EcommerceOrderId == orderId && m.Reason == StockMovementReason.OrderPartialStockRestore)
            .ToListAsync();
    }

    private async Task<List<StockMovement>> FullRestoreMovementsAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        return await context.StockMovements.AsNoTracking()
            .Where(m => m.EcommerceOrderId == orderId && m.Reason == StockMovementReason.OrderStockRestore)
            .ToListAsync();
    }
}
