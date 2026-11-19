using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data.Maintenance;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #749 against real PostgreSQL, through the DI-resolved <see cref="IOrderService"/>: a full
/// refund or chargeback of a Paid order moves it to Refunded and restores its stock exactly
/// once (StockRestoredAt claim + partial unique index), replays and concurrent duplicates are
/// no-ops, mediation and partial refunds only flag, and a non-Paid order is ignored.
/// </summary>
public class RefundStockRestorePostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<RefundStockRestorePostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("74910000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("74910000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("74910000-0000-0000-0000-000000000003");
    private const decimal InitialStock = 1000m;
    private const decimal Quantity = 2m;

    private readonly PostgreSqlDatabaseFixture<RefundStockRestorePostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public RefundStockRestorePostgreSqlTests(PostgreSqlDatabaseFixture<RefundStockRestorePostgreSqlTests> fixture)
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
        context.Stores.Add(new Store(StoreId, "Refund Store", "1 Refund St", null, null, null, null, null, null, "refund-749", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Refund" });
        context.Products.Add(new Product(ProductId, "REFUND749", "Refund Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, InitialStock, 1, now));
        context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductId, Price = 50m, UpdatedAt = now });
        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(PaymentReversal.Refunded, "refunded", OrderAttentionReason.Refunded, "refund")]
    [InlineData(PaymentReversal.ChargedBack, "charged_back", OrderAttentionReason.ChargedBack, "chargeback")]
    public async Task FullReversal_OfPaidOrder_MovesToRefunded_RestoresStockOnce_VoidsSale(
        PaymentReversal reversal, string providerStatus, OrderAttentionReason expectedReason, string noteLabel)
    {
        var orderId = await SeedPaidOrderAsync("7001");
        Assert.Equal(InitialStock - Quantity, await StockAsync());

        await ReverseAsync(orderId, "7001", reversal, providerStatus);

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(PaymentStatus.Refunded, order.PaymentStatus);
        Assert.Equal(expectedReason, order.AttentionReason);
        Assert.True(order.NeedsAttention);
        Assert.NotNull(order.StockRestoredAt);
        var row = Assert.Single(rows);
        Assert.Equal(PaymentStatus.Refunded, row.Status);
        Assert.Equal(providerStatus, row.ProviderStatus);
        Assert.Equal("7001", row.ProviderPaymentId);
        Assert.Equal(row.Amount, row.RefundedAmount);

        Assert.Equal(InitialStock, await StockAsync());
        var movement = Assert.Single(await RestoreMovementsAsync(orderId));
        Assert.Equal(MovementType.Inbound, movement.Type);
        Assert.Equal(Quantity, movement.Quantity);
        Assert.Contains(noteLabel, movement.Notes);
        Assert.Equal(SaleStatus.Voided, await SaleStatusAsync(orderId));
    }

    [Fact]
    public async Task DuplicateRefund_ReplayedAndConcurrent_IsNoOp()
    {
        var orderId = await SeedPaidOrderAsync("7101");

        await Task.WhenAll(
            ReverseAsync(orderId, "7101", PaymentReversal.Refunded, "refunded"),
            ReverseAsync(orderId, "7101", PaymentReversal.Refunded, "refunded"));
        var (afterFirst, _) = await LoadAsync(orderId);

        await ReverseAsync(orderId, "7101", PaymentReversal.Refunded, "refunded");

        var (order, _) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(afterFirst.StockRestoredAt, order.StockRestoredAt);
        Assert.Equal(afterFirst.AttentionRaisedAt, order.AttentionRaisedAt);
        Assert.Equal(InitialStock, await StockAsync());
        Assert.Single(await RestoreMovementsAsync(orderId));
    }

    [Fact]
    public async Task ChargebackAfterRefund_EscalatesFlag_WithoutSecondRestore()
    {
        var orderId = await SeedPaidOrderAsync("7201");
        await ReverseAsync(orderId, "7201", PaymentReversal.Refunded, "refunded");

        await ReverseAsync(orderId, "7201", PaymentReversal.ChargedBack, "charged_back");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(OrderAttentionReason.ChargedBack, order.AttentionReason);
        Assert.Equal("charged_back", Assert.Single(rows).ProviderStatus);
        Assert.Equal(InitialStock, await StockAsync());
        Assert.Single(await RestoreMovementsAsync(orderId));
    }

    [Fact]
    public async Task InMediation_FlagsOnly_StockAndStatusUnchanged_ThenChargebackRefunds()
    {
        var orderId = await SeedPaidOrderAsync("7301");

        await ReverseAsync(orderId, "7301", PaymentReversal.InMediation, "in_mediation");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.InMediation, order.AttentionReason);
        Assert.Null(order.StockRestoredAt);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(rows).Status);
        Assert.Equal(InitialStock - Quantity, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync(orderId));

        await ReverseAsync(orderId, "7301", PaymentReversal.ChargedBack, "charged_back");

        (order, _) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(OrderAttentionReason.ChargedBack, order.AttentionReason);
        Assert.Equal(InitialStock, await StockAsync());
        Assert.Single(await RestoreMovementsAsync(orderId));
    }

    [Fact]
    public async Task PartialRefund_FlagsOnly_RecordsRefundedAmount_NoRestore()
    {
        var orderId = await SeedPaidOrderAsync("7401");

        await ReverseAsync(orderId, "7401", PaymentReversal.PartialRefund, "approved", 20m);

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.PartialRefund, order.AttentionReason);
        var row = Assert.Single(rows);
        Assert.Equal(PaymentStatus.Paid, row.Status);
        Assert.Equal(20m, row.RefundedAmount);
        Assert.Equal(InitialStock - Quantity, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync(orderId));
    }

    [Fact]
    public async Task Refund_OnOrderThatIsNotPaid_IsIgnored()
    {
        var orderId = await SeedOrderAsync();

        await ReverseAsync(orderId, "7501", PaymentReversal.Refunded, "refunded");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        Assert.Null(Assert.Single(rows).ProviderPaymentId);
        Assert.Equal(InitialStock, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync(orderId));
    }

    [Fact]
    public async Task RefundOfTheExtraCharge_OnDoubleChargedOrder_KeepsOrderPaid_NoRestore()
    {
        var orderId = await SeedPaidOrderAsync("7601");
        await ApproveAsync(orderId, "7602");

        await ReverseAsync(orderId, "7602", PaymentReversal.Refunded, "refunded");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.Refunded, order.AttentionReason);
        Assert.Equal(PaymentStatus.Refunded, Assert.Single(rows, r => r.ProviderPaymentId == "7602").Status);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(rows, r => r.ProviderPaymentId == "7601").Status);
        Assert.Equal(InitialStock - Quantity, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync(orderId));
    }

    [Theory]
    [InlineData(PaymentReversal.Refunded, "refunded", OrderAttentionReason.Refunded)]
    [InlineData(PaymentReversal.ChargedBack, "charged_back", OrderAttentionReason.ChargedBack)]
    public async Task FullReversal_OnFulfilledOrder_FlagsAndRecordsAmount_StatusAndStockUnchanged(
        PaymentReversal reversal, string providerStatus, OrderAttentionReason expectedReason)
    {
        var orderId = await SeedPaidOrderAsync("7701");
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Fulfilled), null, StoreId);
        }

        await ReverseAsync(orderId, "7701", reversal, providerStatus);
        var (first, _) = await LoadAsync(orderId);
        await ReverseAsync(orderId, "7701", reversal, providerStatus);

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Fulfilled, order.Status);
        Assert.Equal(expectedReason, order.AttentionReason);
        Assert.True(order.NeedsAttention);
        Assert.Equal(first.AttentionRaisedAt, order.AttentionRaisedAt);
        Assert.Null(order.StockRestoredAt);
        var row = Assert.Single(rows);
        Assert.Equal(PaymentStatus.Refunded, row.Status);
        Assert.Equal(providerStatus, row.ProviderStatus);
        Assert.Equal(row.Amount, row.RefundedAmount);
        Assert.Equal(InitialStock - Quantity, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync(orderId));
        Assert.Equal(SaleStatus.Completed, await SaleStatusAsync(orderId));
    }

    [Fact]
    public async Task Refund_OnCancelledRefundRequiredOrder_RecordsRefund_AutoResolvesFlag_NoStockChange()
    {
        var orderId = await SeedOrderAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, StoreId);
        }

        await Assert.ThrowsAsync<ArggonStores.Domain.Exceptions.PaymentAfterCancellationException>(() => ApproveAsync(orderId, "7801"));
        var (flagged, _) = await LoadAsync(orderId);
        Assert.Equal(OrderAttentionReason.RefundRequired, flagged.AttentionReason);
        Assert.True(flagged.NeedsAttention);
        var stockBefore = await StockAsync();

        await ReverseAsync(orderId, "7801", PaymentReversal.Refunded, "refunded");
        var (first, _) = await LoadAsync(orderId);
        await ReverseAsync(orderId, "7801", PaymentReversal.Refunded, "refunded");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
        Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        Assert.False(order.NeedsAttention);
        Assert.NotNull(order.AttentionResolvedAt);
        Assert.Null(order.AttentionResolvedBy);
        Assert.Equal(first.AttentionResolvedAt, order.AttentionResolvedAt);
        var row = Assert.Single(rows, r => r.ProviderPaymentId == "7801");
        Assert.Equal(PaymentStatus.Refunded, row.Status);
        Assert.Equal(row.Amount, row.RefundedAmount);
        Assert.Equal(stockBefore, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync(orderId));
    }

    [Fact]
    public async Task Refund_OnCancelledOrderWithoutRefundRequired_IsIgnored()
    {
        var orderId = await SeedOrderAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, StoreId);
        }

        await ReverseAsync(orderId, "7901", PaymentReversal.Refunded, "refunded");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        Assert.Null(Assert.Single(rows).ProviderPaymentId);
    }

    [Fact]
    public async Task RefundRacingCancel_RestoresStockExactlyOnce()
    {
        for (var round = 0; round < 5; round++)
        {
            var orderId = await SeedPaidOrderAsync($"{round}8001");

            async Task CancelAsync()
            {
                using var scope = _factory.Services.CreateScope();
                await Task.Yield();
                try
                {
                    await scope.ServiceProvider.GetRequiredService<IOrderService>()
                        .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, StoreId);
                }
                catch (ArggonStores.Domain.Exceptions.OrderConcurrencyException)
                {
                    // The refund won: Refunded -> Cancelled is not a valid transition.
                }
                catch (ArggonStores.Domain.Exceptions.InvalidStatusException)
                {
                }
            }

            await Task.WhenAll(CancelAsync(), ReverseAsync(orderId, $"{round}8001", PaymentReversal.Refunded, "refunded"));

            var (order, _) = await LoadAsync(orderId);
            Assert.Contains(order.Status, new[] { EcommerceOrderStatus.Cancelled, EcommerceOrderStatus.Refunded });
            Assert.NotNull(order.StockRestoredAt);
            Assert.Single(await RestoreMovementsAsync(orderId));
            Assert.Equal(InitialStock, await StockAsync());
            // QA P3 (#823): whichever side wins, the refund lands on the payment row.
            var (_, raceRows) = await LoadAsync(orderId);
            var raceRow = Assert.Single(raceRows, r => r.ProviderPaymentId == $"{round}8001");
            Assert.Equal(PaymentStatus.Refunded, raceRow.Status);
            Assert.Equal(raceRow.Amount, raceRow.RefundedAmount);
        }
    }

    // QA P3 (#823): Cancel won before the refund arrived (no RefundRequired flag): the
    // refund is still recorded on the payment row, with no stock or flag change.
    [Fact]
    public async Task Refund_OnCancelledPaidOrder_RecordsRowWithoutStockOrFlag()
    {
        var orderId = await SeedPaidOrderAsync("7951");
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, StoreId);
        }
        var stockAfterCancel = await StockAsync();
        var restoresAfterCancel = (await RestoreMovementsAsync(orderId)).Count;

        await ReverseAsync(orderId, "7951", PaymentReversal.Refunded, "refunded");
        await ReverseAsync(orderId, "7951", PaymentReversal.Refunded, "refunded");

        var (order, rows) = await LoadAsync(orderId);
        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        var row = Assert.Single(rows, r => r.ProviderPaymentId == "7951");
        Assert.Equal(PaymentStatus.Refunded, row.Status);
        Assert.Equal(row.Amount, row.RefundedAmount);
        Assert.Equal(stockAfterCancel, await StockAsync());
        Assert.Equal(restoresAfterCancel, (await RestoreMovementsAsync(orderId)).Count);
    }

    [Fact]
    public async Task Refund_WithPaymentIdOfAnotherOrderInSameStore_IsIgnored()
    {
        var orderA = await SeedPaidOrderAsync("8101");
        var orderB = await SeedPaidOrderAsync("8102");

        await ReverseAsync(orderB, "8101", PaymentReversal.Refunded, "refunded");

        var (b, bRows) = await LoadAsync(orderB);
        Assert.Equal(EcommerceOrderStatus.Paid, b.Status);
        Assert.Equal(OrderAttentionReason.None, b.AttentionReason);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(bRows).Status);
        var (a, aRows) = await LoadAsync(orderA);
        Assert.Equal(EcommerceOrderStatus.Paid, a.Status);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(aRows).Status);
        Assert.Empty(await RestoreMovementsAsync(orderA));
        Assert.Empty(await RestoreMovementsAsync(orderB));
        Assert.Equal(InitialStock - (2 * Quantity), await StockAsync());
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private async Task ReverseAsync(Guid orderId, string paymentId, PaymentReversal reversal, string providerStatus, decimal? refundedAmount = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            try
            {
                await Task.Yield();
                await orders.ApplyPaymentReversalAsync(orderId, paymentId, reversal, providerStatus, refundedAmount);
                return;
            }
            catch (ArggonStores.Domain.Exceptions.OrderConcurrencyException) when (attempt < 3)
            {
                // Same bounded retry as the webhook dispatcher.
            }
        }
    }

    private async Task ApproveAsync(Guid orderId, string paymentId)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOrderService>()
            .UpdatePaymentStatusAsync(orderId, paymentId, nameof(PaymentStatus.Paid), "approved");
    }

    private async Task<Guid> SeedPaidOrderAsync(string paymentId)
    {
        var orderId = await SeedOrderAsync();
        await ApproveAsync(orderId, paymentId);
        return orderId;
    }

    private async Task<Guid> SeedOrderAsync()
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Refund Customer", "refund@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 100m, 10m, 110m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Refund Product", "", 50m, Quantity, 0.10m, 100m, 10m, 110m)],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), StoreId, "MercadoPago", 110m, PaymentStatus.Pending, now, "pref-749", null, null)],
        };
        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();
        return order.Id;
    }

    private async Task<(EcommerceOrder Order, List<PaymentTransaction> Rows)> LoadAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        var rows = await context.PaymentTransactions.AsNoTracking().Where(t => t.EcommerceOrderId == orderId).OrderBy(t => t.CreatedAt).ToListAsync();
        return (order, rows);
    }

    private async Task<decimal> StockAsync()
    {
        await using var context = _fixture.CreateContext();
        return await context.StoreInventories.AsNoTracking().Where(i => i.StoreId == StoreId && i.ProductId == ProductId).Select(i => i.Stock).SingleAsync();
    }

    private async Task<List<StockMovement>> RestoreMovementsAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        return await context.StockMovements.AsNoTracking()
            .Where(m => m.EcommerceOrderId == orderId && m.Reason == StockMovementReason.OrderStockRestore)
            .ToListAsync();
    }

    private async Task<SaleStatus?> SaleStatusAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        return await context.Sales.AsNoTracking().Where(s => s.OrderId == orderId).Select(s => (SaleStatus?)s.Status).SingleOrDefaultAsync();
    }
}
