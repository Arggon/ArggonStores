using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #759 runtime races against real PostgreSQL, through the DI-resolved
/// <see cref="IOrderService.UpdatePaymentStatusAsync(Guid, string?, string, string?, CancellationToken)"/>
/// (the path the MP webhook processor uses): concurrent approvals with different or
/// equal payment ids, manual Mark-as-Paid followed by the MP approval, the global
/// payment-id index losing cleanly, the conditional SaveOutcome and the stock restore
/// claimed once.
/// </summary>
public class PaymentIdConcurrencyPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<PaymentIdConcurrencyPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("75910000-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("75910000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("75910000-0000-0000-0000-000000000003");
    private const int Rounds = 5;

    private readonly PostgreSqlDatabaseFixture<PaymentIdConcurrencyPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public PaymentIdConcurrencyPostgreSqlTests(PostgreSqlDatabaseFixture<PaymentIdConcurrencyPostgreSqlTests> fixture)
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
            // Builds the global (Provider, ProviderPaymentId) unique index as prod will have it.
            await PaymentIdBackfill.RunAsync(connection, new PaymentIdBackfillOptions());
        }

        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "Payment Id Store", "1 Pay St", null, null, null, null, null, null, "payment-id-759", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Payment Id" });
        context.Products.Add(new Product(ProductId, "PAYID759", "Payment Id Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 1000m, 1, now));
        context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductId, Price = 50m, UpdatedAt = now });
        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ── service-level races (AC: real-Postgres concurrency) ──────────────────

    [Fact]
    public async Task ConcurrentApprovals_DifferentPaymentIds_PendingOrder_TwoRows_DoubleCharge_OneSale()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var orderId = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);

            await Task.WhenAll(ApproveAsync(orderId, $"{round}1001"), ApproveAsync(orderId, $"{round}1002"));

            var (order, rows, sales) = await LoadAsync(orderId);
            Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.Equal(PaymentStatus.Paid, r.Status));
            Assert.Equal(new[] { $"{round}1001", $"{round}1002" }, rows.Select(r => r.ProviderPaymentId).OrderBy(x => x));
            Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
            Assert.NotNull(order.AttentionRaisedAt);
            Assert.Equal(1, sales);
        }
    }

    [Fact]
    public async Task ConcurrentApprovals_DifferentPaymentIds_OnPaidOrder_KeepFirstRow_AddRows_DoubleCharge()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var orderId = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
            await ApproveAsync(orderId, $"{round}2000");
            var (_, before, _) = await LoadAsync(orderId);
            var first = Assert.Single(before);

            await Task.WhenAll(ApproveAsync(orderId, $"{round}2001"), ApproveAsync(orderId, $"{round}2002"));

            var (order, rows, sales) = await LoadAsync(orderId);
            Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
            Assert.Equal(3, rows.Count);
            var firstAfter = Assert.Single(rows, r => r.Id == first.Id);
            Assert.Equal($"{round}2000", firstAfter.ProviderPaymentId);
            Assert.Equal(first.ProviderStatusAt, firstAfter.ProviderStatusAt);
            Assert.Equal(first.ProviderReference, firstAfter.ProviderReference);
            Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
            Assert.Equal(1, sales);
        }
    }

    [Fact]
    public async Task ConcurrentApprovals_SamePaymentId_OneRow_NoFlag_OneSale()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var orderId = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);

            await Task.WhenAll(ApproveAsync(orderId, $"{round}3001"), ApproveAsync(orderId, $"{round}3001"));

            var (order, rows, sales) = await LoadAsync(orderId);
            Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
            var row = Assert.Single(rows);
            Assert.Equal($"{round}3001", row.ProviderPaymentId);
            Assert.Equal("pref-759", row.ProviderReference);
            Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
            Assert.Equal(1, sales);
        }
    }

    [Fact]
    public async Task ManualMarkPaid_ThenMpApproval_IsNotADoubleCharge()
    {
        var orderId = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderService>()
                .UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Paid), null, StoreId);
        }

        await ApproveAsync(orderId, "4001");

        var (order, rows, _) = await LoadAsync(orderId);
        var row = Assert.Single(rows);
        Assert.Equal("4001", row.ProviderPaymentId);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
    }

    [Fact]
    public async Task SamePaymentIdOnAnotherOrder_IsRejectedAsDuplicate()
    {
        var orderA = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        var orderB = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        await ApproveAsync(orderA, "5001");

        using var scope = _factory.Services.CreateScope();
        await Assert.ThrowsAsync<DuplicateProviderPaymentException>(() => scope.ServiceProvider.GetRequiredService<IOrderService>()
            .UpdatePaymentStatusAsync(orderB, "5001", nameof(PaymentStatus.Paid), "approved"));

        var (orderAfter, rows, sales) = await LoadAsync(orderB);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, orderAfter.Status);
        Assert.Null(Assert.Single(rows).ProviderPaymentId);
        Assert.Equal(0, sales);
    }

    // ── raw-row / repository races ───────────────────────────────────────────

    [Fact]
    public async Task ConcurrentInsertOfSamePaymentId_ExactlyOneWins_LoserIsUniqueViolationOnIndex()
    {
        var orderIdA = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        var orderIdB = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);

        async Task<Exception?> InsertAsync(Guid orderId)
        {
            await using var context = _fixture.CreateContext();
            var storeId = await context.EcommerceOrders.AsNoTracking()
                .Where(o => o.Id == orderId)
                .Select(o => o.StoreId)
                .SingleAsync();
            var row = new PaymentTransaction(Guid.NewGuid(), storeId, orderId, "MercadoPago", 10m, PaymentStatus.Pending, DateTime.UtcNow);
            row.RecordProviderPayment("9999", PaymentStatus.Paid, "approved", DateTime.UtcNow);
            context.PaymentTransactions.Add(row);
            return await Record.ExceptionAsync(() => context.SaveChangesAsync());
        }

        var results = await Task.WhenAll(InsertAsync(orderIdA), InsertAsync(orderIdB));

        Assert.Single(results, r => r is null);
        var loser = Assert.IsType<DbUpdateException>(Assert.Single(results, r => r is not null));
        Assert.True(new NpgsqlDbExceptionInspector().IsUniqueViolationOn(loser, PaymentTransaction.ProviderPaymentIdUniqueIndexName));
        await using var verify = _fixture.CreateContext();
        Assert.Equal(1, await verify.PaymentTransactions.CountAsync(t => t.ProviderPaymentId == "9999"));
    }

    [Fact]
    public async Task StockRestoreClaim_SucceedsOnce_AndStockMovementBackstopRejectsSecondRestore()
    {
        var orderId = await SeedOrderAsync(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);

        bool first, second;
        await using (var c1 = _fixture.CreateContext())
        {
            first = await new OrderRepository(c1).TryClaimStockRestoreAsync(orderId, DateTime.UtcNow);
        }
        await using (var c2 = _fixture.CreateContext())
        {
            second = await new OrderRepository(c2).TryClaimStockRestoreAsync(orderId, DateTime.UtcNow);
        }
        Assert.True(first);
        Assert.False(second);

        await using var context = _fixture.CreateContext();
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
        await using (var seed = _fixture.CreateContext())
        {
            Assert.True(await new WebhookEventRepository(seed).AddAsync(new WebhookEvent(Guid.NewGuid(), "MercadoPago", "6001", "{}", DateTime.UtcNow, StoreId)));
        }

        var now = DateTime.UtcNow;
        await using var workerA = _fixture.CreateContext();
        var repoA = new WebhookEventRepository(workerA);
        var claimedA = Assert.Single(await repoA.ClaimPendingAsync(10, now, TimeSpan.FromMinutes(1)));

        // Worker A's lease expires and worker B reclaims the event.
        await using var workerB = _fixture.CreateContext();
        var repoB = new WebhookEventRepository(workerB);
        var claimedB = Assert.Single(await repoB.ClaimPendingAsync(10, now.AddMinutes(2), TimeSpan.FromMinutes(5)));

        claimedA.MarkProcessed();
        Assert.False(await repoA.SaveOutcomeAsync(claimedA));

        claimedB.MarkFailed("boom");
        Assert.True(await repoB.SaveOutcomeAsync(claimedB));

        await using var verify = _fixture.CreateContext();
        var stored = await verify.WebhookEvents.AsNoTracking().SingleAsync();
        Assert.Equal(claimedB.Status, stored.Status);
        Assert.Equal("boom", stored.LastError);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>One webhook-equivalent approval in its own DI scope; retries a 409 once like the processor's budget.</summary>
    private async Task ApproveAsync(Guid orderId, string paymentId)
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
            catch (OrderConcurrencyException) when (attempt < 3)
            {
            }
        }
    }

    private async Task<Guid> SeedOrderAsync(EcommerceOrderStatus status, PaymentStatus paymentStatus)
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), StoreId, Guid.NewGuid(), null!, "Pay Customer", "pay@test.com", null, FulfillmentMethod.Pickup,
            null, null, null, null, null, null, 50m, 5m, 55m, now, status, paymentStatus, null, now)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Payment Id Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), StoreId, "MercadoPago", 55m, PaymentStatus.Pending, now, "pref-759", null, null)],
        };
        context.EcommerceOrders.Add(order);
        await context.SaveChangesAsync();
        return order.Id;
    }

    private async Task<(EcommerceOrder Order, List<PaymentTransaction> Rows, int Sales)> LoadAsync(Guid orderId)
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        var rows = await context.PaymentTransactions.AsNoTracking().Where(t => t.EcommerceOrderId == orderId).OrderBy(t => t.CreatedAt).ToListAsync();
        var sales = await context.Sales.CountAsync(s => s.OrderId == orderId);
        return (order, rows, sales);
    }

    private static StockMovement RestoreMovement(Guid orderId) => new()
    {
        Id = Guid.NewGuid(),
        StoreId = StoreId,
        ProductId = ProductId,
        Quantity = 1m,
        Type = MovementType.Inbound,
        Notes = "restore",
        CreatedAt = DateTime.UtcNow,
        EcommerceOrderId = orderId,
        Reason = StockMovementReason.OrderStockRestore,
    };
}
