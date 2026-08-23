using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed counterpart to the storefront order Paid transition
/// tests that exercised the stock deduction through EF InMemory. The Paid
/// path now uses <see cref="StoreInventoryRepository.TryDeductStockAtomicallyAsync"/>
/// (ExecuteUpdateAsync), which EF InMemory does not support, so these tests
/// run against a real PostgreSQL instance (shared "postgres" collection
/// fixture).
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class OrderPaidBehaviorPostgreSqlTests : IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("dddddddd-0000-0000-0000-000000000002");
    private static readonly Guid ManagerUserId = Guid.Parse("dddddddd-0000-0000-0000-000000000003");
    private static readonly Guid ProductMilkId = Guid.Parse("dddddddd-0000-0000-0000-000000000004");
    private static readonly Guid ZeroPriceProductId = Guid.Parse("dddddddd-0000-0000-0000-000000000005");
    private static readonly Guid CartWithItemsId = Guid.Parse("dddddddd-0000-0000-0000-000000000006");
    private const string StoreSubdomain = "order-paid-test-store";

    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _connectionString;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OrderPaidBehaviorPostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _connectionString = fixture.GetConnectionString($"order_paid_{Guid.NewGuid():N}");
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = _connectionString
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseNpgsql(_connectionString));

                    services.AddScoped<IStoreRepository, StoreRepository>();
                    services.AddScoped<IUserRepository, UserRepository>();
                    services.AddScoped<IProductRepository, ProductRepository>();
                    services.AddScoped<ICategoryRepository, CategoryRepository>();
                    services.AddScoped<ISaleRepository, SaleRepository>();
                    services.AddScoped<IOrderRepository, OrderRepository>();
                    services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
                    services.AddScoped<IStockMovementRepository, StockMovementRepository>();
                    services.AddScoped<ICartRepository, CartRepository>();
                    services.AddScoped<IStoreProductRepository, StoreProductRepository>();
                    services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
                    services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
                    services.AddScoped<ISaleItemRepository, SaleItemRepository>();
                    services.AddScoped<IUnitOfWork, UnitOfWork>();
                    services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.MigrateAsync();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── Tests ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_Returns200_AndDecrementsStock()
    {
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
        Assert.Equal(stockBefore - 1m, stockAfter);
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
        Assert.Equal(0, await db.StockMovements.CountAsync());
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

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal("Paid", updatedOrder.Status);
        Assert.Equal("Paid", updatedOrder.PaymentStatus);
        Assert.NotNull(order.PaidAt);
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
        var order = new EcommerceOrder(Guid.NewGuid(), storeId, Guid.Empty, null, "Jane Doe", "jane@example.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), productId, "Whole Milk 1L", "7891234567890", 10m, 1m, 0.1m, 10m, 1m, 11m)
            ],
            PaymentTransactions =
            [
                new PaymentTransaction(Guid.NewGuid(), "MercadoPago", 11m, PaymentStatus.Pending, now, null, null, null)
            ]
        };

        return order;
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync()) return;

        var now = DateTime.UtcNow;

        await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Test Category" });

        await context.Stores.AddAsync(new Store(StoreId, "Order Paid Test Store", "123 Test Ave", null, null, null, null, null, null, StoreSubdomain, now));

        await context.Products.AddRangeAsync(
            new Product(ProductMilkId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, CategoryId, now, true),
            new Product(ZeroPriceProductId, "9000000000003", "Zero Priced Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));

        await context.Users.AddAsync(new User
        {
            Id = ManagerUserId,
            Username = $"order-paid-manager{Guid.NewGuid():N}"[..20],
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Order Paid Manager",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        });

        await context.StoreProducts.AddRangeAsync(
            new StoreProduct { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductMilkId, AddedAt = now, IsActive = true },
            new StoreProduct { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ZeroPriceProductId, AddedAt = now, IsActive = true });

        await context.StoreInventories.AddRangeAsync(
            new StoreInventory(Guid.NewGuid(), StoreId, ProductMilkId, 100m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreId, ZeroPriceProductId, 50m, 5, now));

        await context.StoreProductPrices.AddRangeAsync(
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductMilkId, Price = 3.99m, UpdatedAt = now },
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ZeroPriceProductId, Price = 0m, UpdatedAt = now });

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
