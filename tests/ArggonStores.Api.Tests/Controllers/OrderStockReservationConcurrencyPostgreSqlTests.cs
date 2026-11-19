using ArggonStores.Application.Orders;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.CashShift;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// task-storefront-stock-reservation: placing an online order reserves stock with the
/// same guarded atomic decrement the POS uses, so two online orders and a POS sale
/// racing for the LAST unit produce exactly one winner and the stock never goes
/// negative. Runs against real PostgreSQL (row locks; EF InMemory cannot race).
/// Also covers release on cancel, expiry and the no-double-deduct Paid transition.
/// </summary>
public class OrderStockReservationConcurrencyPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderStockReservationConcurrencyPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000002");
    private static readonly Guid CashierId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000003");
    private static readonly Guid ProductId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000004");
    private static readonly Guid CartAId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000005");
    private static readonly Guid CartBId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000006");
    private const string StoreSubdomain = "stock-reservation-test-store";

    private readonly PostgreSqlDatabaseFixture<OrderStockReservationConcurrencyPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;

    public OrderStockReservationConcurrencyPostgreSqlTests(PostgreSqlDatabaseFixture<OrderStockReservationConcurrencyPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        var partitionClient = _factory.CreateClient();
        partitionClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _ = partitionClient;
        await _fixture.ResetDatabaseAsync();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await new TestDataBuilder()
            .WithCategory(CategoryId, "Almacén")
            .WithStore(StoreId, "Reservation Test Store", "Av. Siempreviva 742", StoreSubdomain)
            .WithProduct(ProductId, "7790000000001", "Yerba 1kg", UnitType.Unit, 0.21m, CategoryId)
            .WithCashier(CashierId, StoreId, $"resv-cashier{Guid.NewGuid():N}"[..20])
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 1m, 0)
            .WithPrice(StoreId, ProductId, 4850m)
            .SaveAsync(context);

        var now = DateTime.UtcNow;
        foreach (var cartId in new[] { CartAId, CartBId })
        {
            await context.EcommerceCarts.AddAsync(new EcommerceCart(cartId, StoreId, now, "buyer@example.com", 4850m, 1018.50m, 5868.50m, now)
            {
                Items = [new EcommerceCartItem(Guid.NewGuid(), ProductId, "Yerba 1kg", "7790000000001", 4850m, 1m, 0.21m, 4850m, 1018.50m, 5868.50m)]
            });
        }

        await context.SaveChangesAsync();

        var shifts = scope.ServiceProvider.GetRequiredService<ICashShiftService>();
        var shift = await shifts.StartShiftAsync(StoreId, CashierId, new StartShiftRequest { OpeningBalance = 1000m });
        Assert.False(shift.IsError);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task TwoOnlineOrdersAndPosSale_RaceForLastUnit_ExactlyOneWins()
    {
        var outcomes = await Task.WhenAll(
            Attempt(() => PlaceOrderAsync(CartAId)),
            Attempt(() => PlaceOrderAsync(CartBId)),
            Attempt(PosSaleAsync));

        Assert.Equal(1, outcomes.Count(ok => ok));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventory = await db.StoreInventories.AsNoTracking().SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductId);
        Assert.Equal(0m, inventory.Stock);

        var reservedOrders = await db.EcommerceOrders.CountAsync(o => o.StockReserved);
        var completedSales = await db.Sales.CountAsync();
        Assert.Equal(1, reservedOrders + completedSales);
    }

    [Fact]
    public async Task ReservedOrder_BlocksPosSale_ThenPaidDoesNotDeductAgain()
    {
        var order = await PlaceOrderAsync(CartAId);

        Assert.False(await Attempt(PosSaleAsync));

        using (var scope = _factory.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            var paid = await orders.UpdateOrderStatusAsync(order.Id, "Paid", CashierId.ToString(), StoreId);
            Assert.Equal("Paid", paid.Status);
        }

        Assert.Equal(0m, await GetStockAsync());
        Assert.False(await IsReservedAsync(order.Id));
    }

    [Fact]
    public async Task CancelPendingOrder_ReleasesReservedUnit_Once()
    {
        var order = await PlaceOrderAsync(CartAId);
        Assert.Equal(0m, await GetStockAsync());

        using (var scope = _factory.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            await orders.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);
        }

        Assert.Equal(1m, await GetStockAsync());
        Assert.False(await IsReservedAsync(order.Id));

        // The released unit is sellable again in the POS.
        Assert.True(await Attempt(PosSaleAsync));
        Assert.Equal(0m, await GetStockAsync());
    }

    [Fact]
    public async Task ExpiredReservation_IsCancelledAndReleased()
    {
        var order = await PlaceOrderAsync(CartAId);

        using (var scope = _factory.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            var cancelled = await orders.ExpireStaleReservationsAsync(TimeSpan.Zero, TimeSpan.Zero);
            Assert.Equal(1, cancelled);
        }

        using var verify = _factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<PosDbContext>();
        var stored = await db.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        Assert.Equal(EcommerceOrderStatus.Cancelled, stored.Status);
        Assert.False(stored.StockReserved);
        Assert.Equal(1m, await GetStockAsync());
    }

    [Fact]
    public async Task ConcurrentCancelAndExpiry_RestoreStockOnlyOnce()
    {
        var order = await PlaceOrderAsync(CartAId);

        await Task.WhenAll(
            Attempt(async () =>
            {
                using var scope = _factory.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IOrderService>().UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);
            }),
            Attempt(async () =>
            {
                using var scope = _factory.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IOrderService>().ExpireStaleReservationsAsync(TimeSpan.Zero, TimeSpan.Zero);
            }));

        Assert.Equal(1m, await GetStockAsync());
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static async Task<bool> Attempt(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
        {
            return false;
        }
    }

    private async Task<EcommerceOrderDto> PlaceOrderAsync(Guid cartId)
    {
        using var scope = _factory.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
        return await orders.CreateOrderAsync(new CreateOrderRequest
        {
            CartId = cartId,
            CustomerName = "Compradora",
            CustomerEmail = "buyer@example.com",
            FulfillmentMethod = "Pickup",
            PaymentMethod = "Cash"
        }, StoreId);
    }

    private async Task PosSaleAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var sales = scope.ServiceProvider.GetRequiredService<ISaleService>();
        await sales.CreateSaleAsync(StoreId, new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }],
            CashTendered = 10000m,
            PaymentMethod = "Cash"
        }, CashierId);
    }

    private async Task<decimal> GetStockAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        return (await db.StoreInventories.AsNoTracking().SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductId)).Stock;
    }

    private async Task<bool> IsReservedAsync(Guid orderId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        return await db.EcommerceOrders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.StockReserved).SingleAsync();
    }
}
