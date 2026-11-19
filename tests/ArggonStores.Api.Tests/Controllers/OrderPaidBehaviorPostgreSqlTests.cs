using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed counterpart to the storefront order Paid transition
/// tests that exercised the stock deduction through EF InMemory. The Paid
/// path now uses <see cref="StoreInventoryRepository.TryDeductStockAtomicallyAsync"/>
/// (ExecuteUpdateAsync), which EF InMemory does not support, so these tests
/// run against a real PostgreSQL instance (shared per-class fixture + factory).
/// </summary>
public class OrderPaidBehaviorPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderPaidBehaviorPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("dddddddd-0000-0000-0000-000000000002");
    private static readonly Guid ManagerUserId = Guid.Parse("dddddddd-0000-0000-0000-000000000003");
    private static readonly Guid ProductMilkId = Guid.Parse("dddddddd-0000-0000-0000-000000000004");
    private static readonly Guid ZeroPriceProductId = Guid.Parse("dddddddd-0000-0000-0000-000000000005");
    private static readonly Guid CartWithItemsId = Guid.Parse("dddddddd-0000-0000-0000-000000000006");
    private const string StoreSubdomain = "order-paid-test-store";

    private readonly PostgreSqlDatabaseFixture<OrderPaidBehaviorPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OrderPaidBehaviorPostgreSqlTests(PostgreSqlDatabaseFixture<OrderPaidBehaviorPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_Returns200_AndDecrementsStock()
    {
        // task-storefront-stock-reservation: the unit is reserved (deducted) when the
        // order is placed; the Paid transition must not deduct it a second time.
        decimal stockBeforeOrder;
        using (var scopeInitial = _factory.Services.CreateScope())
        {
            var ctxInitial = scopeInitial.ServiceProvider.GetRequiredService<PosDbContext>();
            stockBeforeOrder = (await ctxInitial.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId)).Stock;
        }

        var createRequest = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Stock Test",
            CustomerEmail = "stock@test.com",
            FulfillmentMethod = "Pickup"
        };
        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdOrder = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(createdOrder);

        using var scopeBefore = _factory.Services.CreateScope();
        var ctxBefore = scopeBefore.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryBefore = await ctxBefore.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockBefore = inventoryBefore.Stock;
        Assert.Equal(stockBeforeOrder - 1m, stockBefore);

        SetAuthorization(ManagerUserId);
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{createdOrder.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updatedOrder = await updateResponse.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
        Assert.NotNull(updatedOrder);
        Assert.Equal("Paid", updatedOrder.Status);
        Assert.Equal("Paid", updatedOrder.PaymentStatus);
        Assert.NotNull(updatedOrder.PaidAt);

        using var scopeAfter = _factory.Services.CreateScope();
        var ctxAfter = scopeAfter.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryAfter = await ctxAfter.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockAfter = inventoryAfter.Stock;
        Assert.Equal(stockBefore, stockAfter);
        Assert.Equal(stockBeforeOrder - 1m, stockAfter);
        Assert.True(stockAfter >= 0m);
    }

    [Fact]
    public async Task UpdateOrderStatus_CancelPaidOrder_RefundsStock()
    {
        var createRequest = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Refund Test",
            CustomerEmail = "refund@test.com",
            FulfillmentMethod = "Pickup"
        };
        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", createRequest);
        var createdOrder = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(createdOrder);

        SetAuthorization(ManagerUserId);
        var paidResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{createdOrder.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });
        Assert.Equal(HttpStatusCode.OK, paidResponse.StatusCode);

        using var scopeAfterPay = _factory.Services.CreateScope();
        var ctxAfterPay = scopeAfterPay.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryAfterPay = await ctxAfterPay.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockAfterPay = inventoryAfterPay.Stock;

        var cancelResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{createdOrder.Id}/status",
            new UpdateOrderStatusRequest { Status = "Cancelled" });

        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);

        var cancelledOrder = await cancelResponse.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
        Assert.NotNull(cancelledOrder);
        Assert.Equal("Cancelled", cancelledOrder.Status);
        Assert.Equal("Refunded", cancelledOrder.PaymentStatus);

        using var scopeAfterCancel = _factory.Services.CreateScope();
        var ctxAfterCancel = scopeAfterCancel.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryAfterCancel = await ctxAfterCancel.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockAfterCancel = inventoryAfterCancel.Stock;
        Assert.Equal(stockAfterPay + 1m, stockAfterCancel);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_BumpsStockVersion()
    {
        using var anonymousClient = _factory.CreateClient();
        anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        var createResponse = await anonymousClient.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={StoreSubdomain}",
            new CreateOrderRequest
            {
                CartId = CartWithItemsId,
                CustomerName = "Stock Version Buyer",
                CustomerEmail = "buyer@test.com",
                FulfillmentMethod = "Pickup"
            });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var order = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        SetAuthorization(ManagerUserId);
        var before = await GetStockVersionAsync();

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_ProductWithZeroStorePrice_Returns400AndNothingPersists()
    {
        var cartId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var now = DateTime.UtcNow;
            await context.EcommerceCarts.AddAsync(new EcommerceCart(cartId, StoreId, now, "buyer@example.com", 5.00m, 0.50m, 5.50m, now)
            {
                Items =
                [
                    new EcommerceCartItem(Guid.NewGuid(), ZeroPriceProductId, "Zero Priced Product", "9000000000003", 5.00m, 1m, 0.10m, 5.00m, 0.50m, 5.50m)
                ]
            });
            await context.SaveChangesAsync();
        }

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new CreateOrderRequest
        {
            CartId = cartId,
            CustomerName = "Zero Price Buyer",
            CustomerEmail = "buyer@example.com",
            FulfillmentMethod = "Pickup"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var order = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        SetAuthorization(ManagerUserId);
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.BadRequest, updateResponse.StatusCode);
        var body = await updateResponse.Content.ReadAsStringAsync();
        Assert.Contains("no price configured for this store", body, StringComparison.OrdinalIgnoreCase);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await db.Sales.CountAsync());
        Assert.Equal(0, await db.SaleItems.CountAsync());
        // Only the placement reservation movement exists; the failed Paid added nothing.
        Assert.Equal(0, await db.StockMovements.CountAsync(sm => sm.Notes == null || !sm.Notes.EndsWith(" reserved")));
        var storedOrder = await db.EcommerceOrders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, storedOrder.Status);
    }

    [Fact]
    public async Task UpdateOrderStatusAsync_WhenSetToPaid_UpdatesPaymentAndOrderStatus()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var order = CreateOrder(StoreId, ProductMilkId);
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        var orderService = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var updatedOrder = await orderService.UpdateOrderStatusAsync(order.Id, "Paid", "webhook-user");

        Assert.Equal("Paid", updatedOrder.Status);
        Assert.Equal("Paid", updatedOrder.PaymentStatus);

        // #746: the paid transaction clears the ChangeTracker and reloads the order under
        // the row lock, so the local instance is detached; assert the persisted row.
        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var stored = await db.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        Assert.Equal(EcommerceOrderStatus.Paid, stored.Status);
        Assert.Equal(PaymentStatus.Paid, stored.PaymentStatus);
        Assert.NotNull(stored.PaidAt);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_ReservedOrder_WritesExactlyOneNetOutboundMovementPerItem()
    {
        // #757: the reservation at placement writes the outbound movement; consuming it
        // on Paid must not log the units leaving a second time.
        decimal stockBeforeOrder;
        using (var scopeInitial = _factory.Services.CreateScope())
        {
            var ctxInitial = scopeInitial.ServiceProvider.GetRequiredService<PosDbContext>();
            stockBeforeOrder = (await ctxInitial.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId)).Stock;
        }

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Movement Test",
            CustomerEmail = "movement@test.com",
            FulfillmentMethod = "Pickup"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdOrder = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(createdOrder);

        SetAuthorization(ManagerUserId);
        var paidResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{createdOrder!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });
        Assert.Equal(HttpStatusCode.OK, paidResponse.StatusCode);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var order = await db.EcommerceOrders.Include(o => o.Items).AsNoTracking().SingleAsync(o => o.Id == createdOrder.Id);
        var movements = await db.StockMovements.AsNoTracking()
            .Where(sm => sm.Notes != null && sm.Notes.Contains(order.OrderToken))
            .ToListAsync();

        foreach (var item in order.Items)
        {
            var forItem = movements.Where(m => m.ProductId == item.ProductId).ToList();
            var outboundRow = Assert.Single(forItem, m => m.Type == MovementType.Outbound);
            // Audit trail: the manager who marked it paid is stamped on the kept row.
            Assert.Equal(ManagerUserId, outboundRow.UserId);
            var net = forItem.Sum(m => m.Type == MovementType.Outbound ? m.Quantity : -m.Quantity);
            Assert.Equal(item.Quantity, net);
        }

        var stockAfter = (await db.StoreInventories.AsNoTracking().FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId)).Stock;
        Assert.Equal(stockBeforeOrder - 1m, stockAfter);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_UnreservedLegacyOrder_StillWritesOneOutboundMovement()
    {
        // #757 guard: orders without a reservation deduct on Paid and must keep logging it.
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var order = CreateOrder(StoreId, ProductMilkId);
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();
        Assert.False(order.StockReserved);

        var orderService = scope.ServiceProvider.GetRequiredService<IOrderService>();
        await orderService.UpdateOrderStatusAsync(order.Id, "Paid", "webhook-user");

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var outbound = await db.StockMovements.AsNoTracking()
            .CountAsync(sm => sm.ProductId == ProductMilkId && sm.Type == MovementType.Outbound);
        Assert.Equal(1, outbound);
    }

    [Fact]
    public async Task UpdatePaymentStatus_WebhookPaid_ReservedOrder_WritesExactlyOneOutboundMovementPerItem()
    {
        // #757 webhook path (MercadoPago payment approved → UpdatePaymentStatusAsync):
        // a reserved order must keep only its placement movement.
        Guid orderId;
        string? token;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var context = seedScope.ServiceProvider.GetRequiredService<PosDbContext>();
            var order = CreateOrder(StoreId, ProductMilkId);
            order.MarkStockReserved();
            await context.EcommerceOrders.AddAsync(order);
            foreach (var item in order.Items)
            {
                await context.StockMovements.AddAsync(new StockMovement
                {
                    Id = Guid.NewGuid(),
                    ProductId = item.ProductId,
                    StoreId = StoreId,
                    Quantity = item.Quantity,
                    Type = MovementType.Outbound,
                    CreatedAt = DateTime.UtcNow,
                    Notes = $"Order {order.OrderToken} reserved"
                });
            }

            await context.SaveChangesAsync();
            orderId = order.Id;
            token = order.OrderToken;
        }

        decimal stockBefore;
        using (var stockScope = _factory.Services.CreateScope())
        {
            var ctx = stockScope.ServiceProvider.GetRequiredService<PosDbContext>();
            stockBefore = (await ctx.StoreInventories.AsNoTracking().FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId)).Stock;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var orderService = scope.ServiceProvider.GetRequiredService<IOrderService>();
            var result = await orderService.UpdatePaymentStatusAsync(orderId, "mp-payment-757", nameof(PaymentStatus.Paid));
            Assert.Equal(nameof(EcommerceOrderStatus.Paid), result.Status);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var stored = await db.EcommerceOrders.Include(o => o.Items).AsNoTracking().SingleAsync(o => o.Id == orderId);
        Assert.Equal(1, await db.Sales.CountAsync(sa => sa.OrderId == orderId));
        foreach (var item in stored.Items)
        {
            var outbound = await db.StockMovements.AsNoTracking()
                .Where(sm => sm.ProductId == item.ProductId && sm.Type == MovementType.Outbound)
                .ToListAsync();
            var row = Assert.Single(outbound);
            Assert.Equal($"Order {token} reserved", row.Notes);
            Assert.Equal(item.Quantity, row.Quantity);
        }

        var stockAfter = (await db.StoreInventories.AsNoTracking().FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId)).Stock;
        Assert.Equal(stockBefore, stockAfter);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<string> GetStockVersionAsync()
    {
        var response = await _client.GetAsync($"/api/stores/{StoreId}/version");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);
        Assert.NotNull(body);
        return body!.StockVersion;
    }

    private void SetAuthorization(Guid userId)
    {
        var token = GenerateTestToken(userId, "Manager", StoreId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new("StoreId", storeId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static EcommerceOrder CreateOrder(Guid storeId, Guid productId)
    {
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), storeId, Guid.Empty, null!, "Jane Doe", "jane@example.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), productId, "Whole Milk 1L", "7891234567890", 10m, 1m, 0.1m, 10m, 1m, 11m)
            ],
            PaymentTransactions =
            [
                new PaymentTransaction(Guid.NewGuid(), storeId, "MercadoPago", 11m, PaymentStatus.Pending, now, null, null, null)
            ]
        };

        return order;
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var builder = new TestDataBuilder()
            .WithCategory(CategoryId, "Test Category")
            .WithStore(StoreId, "Order Paid Test Store", "123 Test Ave", StoreSubdomain)
            .WithProduct(ProductMilkId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, CategoryId)
            .WithProduct(ZeroPriceProductId, "9000000000003", "Zero Priced Product", UnitType.Unit, 0.10m, CategoryId)
            .WithUser(ManagerUserId, $"order-paid-manager{Guid.NewGuid():N}"[..20], "Manager123!", "Order Paid Manager", UserRole.Manager, StoreId)
            .WithStoreProduct(StoreId, ProductMilkId)
            .WithStoreProduct(StoreId, ZeroPriceProductId)
            .WithInventory(StoreId, ProductMilkId, 100m, 10)
            .WithInventory(StoreId, ZeroPriceProductId, 50m, 5)
            .WithPrice(StoreId, ProductMilkId, 3.99m)
            .WithPrice(StoreId, ZeroPriceProductId, 0m);
        await builder.SaveAsync(context);

        await context.EcommerceCarts.AddAsync(new EcommerceCart(CartWithItemsId, StoreId, now, "john@example.com", 3.99m, 0.40m, 4.39m, now)
        {
            Items =
            [
                new EcommerceCartItem(Guid.NewGuid(), ProductMilkId, "Whole Milk 1L", "7891234567890", 3.99m, 1m, 0.10m, 3.99m, 0.40m, 4.39m)
            ]
        });

        await context.SaveChangesAsync();
    }

    private sealed class StockVersionResponse
    {
        public string StockVersion { get; set; } = null!;
    }
}
