using System.Net;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Sales;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class OrderServiceTests : IClassFixture<PostgreSqlDatabaseFixture<OrderServiceTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<OrderServiceTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private string _cashierToken = null!;

    private static readonly Guid ProductMilkId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProductBananasId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ManagerUserId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static readonly Guid CartWithItemsId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CartEmptyId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid SeededOrderId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid StoreId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid SeededOrderSourceCartId = Guid.Parse("abababab-abab-abab-abab-abababababab");
    private const string StoreSubdomain = "order-test-store";

    public OrderServiceTests(PostgreSqlDatabaseFixture<OrderServiceTests> fixture)
    {
        _fixture = fixture;
        // Fail-closed; storefront act uses subdomain/JWT RunAs (Security #1038 P2).
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { username = "cashier1", password = "Test123!" });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        _cashierToken = login.GetProperty("accessToken").GetString()!;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _cashierToken);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    private async Task<string> GetManagerToken()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { username = "manager1", password = "Manager123!" });
        var loginResult = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        return loginResult.GetProperty("accessToken").GetString()!;
    }

    [Fact]
    public async Task CreateOrder_WithValidCart_Returns201_WithCorrectTotals()
    {
        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            CustomerPhone = "555-1234",
            FulfillmentMethod = "Pickup"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var order = await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);
        Assert.NotEqual(Guid.Empty, order.Id);
        Assert.False(string.IsNullOrWhiteSpace(order.OrderToken));
        Assert.Equal("PendingPayment", order.Status);
        Assert.Equal("Pending", order.PaymentStatus);
        Assert.Equal(4.39m, order.Total);

        await using var context = _fixture.CreateContext();
        var storedOrder = await context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleAsync(o => o.Id == order.Id);
        Assert.Equal(StoreId, storedOrder.StoreId);
        Assert.Equal(CartWithItemsId, storedOrder.SourceCartId);
        Assert.Equal("John Doe", storedOrder.CustomerName);
        Assert.Equal("john@example.com", storedOrder.CustomerEmail);
        Assert.Equal(3.99m, storedOrder.SubTotal);
        Assert.Equal(0.40m, storedOrder.TaxTotal);
        Assert.Equal(4.39m, storedOrder.Total);
        Assert.Single(storedOrder.Items);
    }

    /// <summary>
    /// Spec customer-accounts "Guest checkout remains supported": an unauthenticated
    /// shopper can still create an order, which must have no customer association.
    /// </summary>
    [Fact]
    public async Task CreateOrder_WithoutAuthentication_CreatesOrderWithoutCustomer()
    {
        // a client with NO Authorization header — guest checkout requires no auth
        using var guestClient = _factory.CreateClient();
        guestClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Guest Shopper",
            CustomerEmail = "guest@example.com",
            FulfillmentMethod = "Pickup"
        };

        var response = await guestClient.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        await using var context = _fixture.CreateContext();
        var storedOrder = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        Assert.Null(storedOrder.CustomerId);
    }

    [Fact]
    public async Task CreateOrder_WithNonExistentCart_Returns404()
    {
        var request = new CreateOrderRequest
        {
            CartId = Guid.NewGuid(),
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = "Pickup"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithEmptyCart_Returns400()
    {
        var request = new CreateOrderRequest
        {
            CartId = CartEmptyId,
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = "Pickup"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithMissingCustomerName_Returns400()
    {
        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = "Pickup"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── Delivery capability gating (spec store-commerce-capabilities-140) ──

    [Fact]
    public async Task CreateOrder_DeliveryEnabled_CreatesDeliveryOrder()
    {
        // The seeded store has no settings row: delivery defaults to enabled.
        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = "Delivery",
            ShippingAddressLine1 = "Calle 1",
            City = "Quito",
            StateOrProvince = "Pichincha"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);
    }

    [Fact]
    public async Task CreateOrder_DeliveryDisabled_RejectsDeliveryOrder()
    {
        await using (var context = _fixture.CreateContext())
        {
            var settings = new StoreSettings(Guid.NewGuid(), StoreId);
            settings.UpdateDeliveryEnabled(false);
            context.StoreSettings.Add(settings);
            await context.SaveChangesAsync();
        }

        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = "Delivery",
            ShippingAddressLine1 = "Calle 1",
            City = "Quito",
            StateOrProvince = "Pichincha"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verifyContext = _fixture.CreateContext();
        Assert.False(await verifyContext.EcommerceOrders.AnyAsync(o => o.SourceCartId == CartWithItemsId));
    }

    [Fact]
    public async Task CreateOrder_DeliveryDisabled_StillAllowsPickupOrder()
    {
        await using (var context = _fixture.CreateContext())
        {
            var settings = new StoreSettings(Guid.NewGuid(), StoreId);
            settings.UpdateDeliveryEnabled(false);
            context.StoreSettings.Add(settings);
            await context.SaveChangesAsync();
        }

        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = "Pickup"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithMissingCustomerEmail_Returns400()
    {
        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "John Doe",
            CustomerEmail = "",
            FulfillmentMethod = "Pickup"
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_ExistingOrder_Returns200()
    {
        var response = await _client.GetAsync($"/api/storefront/orders/{SeededOrderId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var order = await response.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
        Assert.NotNull(order);
        Assert.Equal(SeededOrderId, order.Id);
        Assert.Equal("Seeded Customer", order.CustomerName);
        Assert.Equal("PendingPayment", order.Status);
    }

    [Fact]
    public async Task GetOrderById_NonExistentOrder_Returns404()
    {
        var response = await _client.GetAsync($"/api/storefront/orders/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_OtherStoreOrder_Returns404()
    {
        var otherStoreId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        Guid otherOrderId;
        await using (var context = _fixture.CreateContext())
        {
            await context.Stores.AddAsync(new Store(otherStoreId, "Other Store", "Other Address", null, null, null, null, null, null, "other-store", DateTime.UtcNow));

            var otherOrder = new EcommerceOrder(Guid.NewGuid(), otherStoreId, CartWithItemsId, null!, "Other Customer", "other@example.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 1.00m, 0.10m, 1.10m, DateTime.UtcNow, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, DateTime.UtcNow) { Items = [] };
            await context.EcommerceOrders.AddAsync(otherOrder);
            await context.SaveChangesAsync();
            otherOrderId = otherOrder.Id;
        }

        var response = await _client.GetAsync($"/api/storefront/orders/{otherOrderId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_UserWithNoStore_Returns403()
    {
        var noStoreUserId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        await using (var context = _fixture.CreateContext())
        {
            await context.Users.AddAsync(new User
            {
                Id = noStoreUserId,
                Username = "nostore",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "No Store User",
                Role = UserRole.Cashier,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { username = "nostore", password = "Test123!" });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        var noStoreToken = login.GetProperty("accessToken").GetString()!;

        using var noStoreClient = _factory.CreateClient();
        noStoreClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", noStoreToken);

        var response = await noStoreClient.GetAsync($"/api/storefront/orders/{SeededOrderId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetOrders_ReturnsPaginatedList()
    {
        var response = await _client.GetAsync("/api/storefront/orders?page=1&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.True(result.GetProperty("totalCount").GetInt32() >= 1);
        Assert.True(result.GetProperty("items").GetArrayLength() >= 1);
        Assert.Equal(1, result.GetProperty("page").GetInt32());
        Assert.Equal(10, result.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task GetOrders_WithStatusFilter_FiltersResults()
    {
        var response = await _client.GetAsync("/api/storefront/orders?status=PendingPayment");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");
        foreach (var item in items.EnumerateArray())
        {
            Assert.Equal("PendingPayment", item.GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task GetOrders_WithInvalidStatusFilter_ReturnsAll()
    {
        var response = await _client.GetAsync("/api/storefront/orders?status=NotARealStatus");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.True(result.GetProperty("totalCount").GetInt32() >= 1);
    }

    [Fact]
    public async Task UpdateOrderStatus_NonExistentOrder_Returns404()
    {
        var response = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{Guid.NewGuid()}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdateOrderStatus_OtherStoreOrder_Returns404()
    {
        var otherStoreId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        Guid otherOrderId;
        await using (var context = _fixture.CreateContext())
        {
            await context.Stores.AddAsync(new Store(otherStoreId, "Other Store", "Other Address", null, null, null, null, null, null, "other-store", DateTime.UtcNow));

            var otherOrder = new EcommerceOrder(Guid.NewGuid(), otherStoreId, CartWithItemsId, null!, "Other Customer", "other@example.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 1.00m, 0.10m, 1.10m, DateTime.UtcNow, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, DateTime.UtcNow) { Items = [] };
            await context.EcommerceOrders.AddAsync(otherOrder);
            await context.SaveChangesAsync();
            otherOrderId = otherOrder.Id;
        }

        var response = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{otherOrderId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdateOrderStatus_UserWithNoStore_Returns403()
    {
        var noStoreUserId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        await using (var context = _fixture.CreateContext())
        {
            await context.Users.AddAsync(new User
            {
                Id = noStoreUserId,
                Username = "nostore2",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "No Store User 2",
                Role = UserRole.Manager,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { username = "nostore2", password = "Test123!" });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        var noStoreToken = login.GetProperty("accessToken").GetString()!;

        using var noStoreClient = _factory.CreateClient();
        noStoreClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", noStoreToken);

        var response = await noStoreClient.PutAsJsonAsync(
            $"/api/storefront/orders/{SeededOrderId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateOrderStatus_InvalidStatus_Returns400()
    {
        var response = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{SeededOrderId}/status",
            new UpdateOrderStatusRequest { Status = "InvalidStatus" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateOrderStatus_SetsProcessedBy()
    {
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{SeededOrderId}/status",
            new UpdateOrderStatusRequest { Status = "Cancelled" });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updatedOrder = await updateResponse.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
        Assert.NotNull(updatedOrder);
        Assert.NotNull(updatedOrder.ProcessedBy);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var dairy = new Category { Id = DairyCategoryId, Name = "Dairy" };
        var produce = new Category { Id = ProduceCategoryId, Name = "Produce" };
        await context.Categories.AddRangeAsync(dairy, produce);

        await context.Stores.AddAsync(new Store(StoreId, "Order Test Store", "456 Checkout Rd", null, null, null, null, null, null, StoreSubdomain, now));

        await context.Products.AddRangeAsync(
            new Product(ProductMilkId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, DairyCategoryId, now, true),
            new Product(ProductBananasId, "2001234567890", "Bananas", null, UnitType.Weight, 0.10m, ProduceCategoryId, now, true));

        await context.Users.AddRangeAsync(
            new User
            {
                Id = CashierUserId,
                Username = "cashier1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "Cashier One",
                Role = UserRole.Cashier,
                StoreId = StoreId,
                IsActive = true,
                CreatedAt = now
            },
            new User
            {
                Id = ManagerUserId,
                Username = "manager1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
                FullName = "Manager One",
                Role = UserRole.Manager,
                StoreId = StoreId,
                IsActive = true,
                CreatedAt = now
            });

        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductMilkId,
            AddedAt = now,
            IsActive = true
        });

        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductMilkId, 100m, 10, now));

        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductMilkId,
            Price = 3.99m,
            UpdatedAt = now
        });

        var cartWithItems = new EcommerceCart(CartWithItemsId, StoreId, now, "john@example.com", 3.99m, 0.40m, 4.39m, now)
        {
            Items = [
                new EcommerceCartItem(Guid.NewGuid(), ProductMilkId, "Whole Milk 1L", "7891234567890", 3.99m, 1m, 0.10m, 3.99m, 0.40m, 4.39m)
            ]
        };

        var cartEmpty = new EcommerceCart(CartEmptyId, StoreId, now, "empty@example.com", 0m, 0m, 0m, now) { Items = [] };

        await context.EcommerceCarts.AddRangeAsync(cartWithItems, cartEmpty);

        var seededOrder = new EcommerceOrder(SeededOrderId, StoreId, SeededOrderSourceCartId, null!, "Seeded Customer", "seeded@example.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 3.99m, 0.40m, 4.39m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items = [
                new EcommerceOrderItem(Guid.NewGuid(), ProductMilkId, "Whole Milk 1L", "7891234567890", 3.99m, 1m, 0.10m, 3.99m, 0.40m, 4.39m)
            ]
        };

        await context.EcommerceOrders.AddAsync(seededOrder);
        await context.SaveChangesAsync();
    }
}
