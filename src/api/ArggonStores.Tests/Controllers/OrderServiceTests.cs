using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class OrderServiceTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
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
    private const string StoreSubdomain = "order-test-store";

    public OrderServiceTests()
    {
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
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"OrderTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options
                            .UseInMemoryDatabase(dbName)
                            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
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
        await _factory.DisposeAsync();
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
            FulfillmentMethod = FulfillmentMethod.Pickup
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

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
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

    [Fact]
    public async Task CreateOrder_WithNonExistentCart_Returns404()
    {
        var request = new CreateOrderRequest
        {
            CartId = Guid.NewGuid(),
            CustomerName = "John Doe",
            CustomerEmail = "john@example.com",
            FulfillmentMethod = FulfillmentMethod.Pickup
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
            FulfillmentMethod = FulfillmentMethod.Pickup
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
            FulfillmentMethod = FulfillmentMethod.Pickup
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithMissingCustomerEmail_Returns400()
    {
        var request = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "John Doe",
            CustomerEmail = "",
            FulfillmentMethod = FulfillmentMethod.Pickup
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
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        await context.Stores.AddAsync(new Store
        {
            Id = otherStoreId,
            Name = "Other Store",
            Address = "Other Address",
            Subdomain = "other-store",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

        var otherOrder = new EcommerceOrder
        {
            Id = Guid.NewGuid(),
            StoreId = otherStoreId,
            SourceCartId = CartWithItemsId,
            CustomerName = "Other Customer",
            CustomerEmail = "other@example.com",
            FulfillmentMethod = FulfillmentMethod.Pickup,
            SubTotal = 1.00m,
            TaxTotal = 0.10m,
            Total = 1.10m,
            Status = EcommerceOrderStatus.PendingPayment,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Items = []
        };
        await context.EcommerceOrders.AddAsync(otherOrder);
        await context.SaveChangesAsync();

        var response = await _client.GetAsync($"/api/storefront/orders/{otherOrder.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderById_UserWithNoStore_Returns403()
    {
        var noStoreUserId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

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

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { username = "nostore", password = "Test123!" });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        var noStoreToken = login.GetProperty("accessToken").GetString()!;

        using var noStoreClient = _factory.CreateClient();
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
    public async Task UpdateOrderStatus_ToPaid_Returns200_AndDecrementsStock()
    {
        var createRequest = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Stock Test",
            CustomerEmail = "stock@test.com",
            FulfillmentMethod = FulfillmentMethod.Pickup
        };
        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdOrder = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(createdOrder);

        var productBefore = await _client.GetFromJsonAsync<JsonElement>("/api/products/barcode/7891234567890", JsonOptions);
        Assert.NotNull(productBefore.GetProperty("id").GetString());

        using var scopeBefore = _factory.Services.CreateScope();
        var ctxBefore = scopeBefore.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryBefore = await ctxBefore.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockBefore = inventoryBefore.Stock;

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{createdOrder.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updatedOrder = await updateResponse.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
        Assert.NotNull(updatedOrder);
        Assert.Equal("Paid", updatedOrder.Status);
        Assert.Equal("Paid", updatedOrder.PaymentStatus);
        Assert.NotNull(updatedOrder.PaidAt);

        var productAfter = await _client.GetFromJsonAsync<JsonElement>("/api/products/barcode/7891234567890", JsonOptions);
        Assert.NotNull(productAfter.GetProperty("id").GetString());

        using var scopeAfter = _factory.Services.CreateScope();
        var ctxAfter = scopeAfter.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryAfter = await ctxAfter.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockAfter = inventoryAfter.Stock;
        Assert.Equal(stockBefore - 1m, stockAfter);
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
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        await context.Stores.AddAsync(new Store
        {
            Id = otherStoreId,
            Name = "Other Store",
            Address = "Other Address",
            Subdomain = "other-store",
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

        var otherOrder = new EcommerceOrder
        {
            Id = Guid.NewGuid(),
            StoreId = otherStoreId,
            SourceCartId = CartWithItemsId,
            CustomerName = "Other Customer",
            CustomerEmail = "other@example.com",
            FulfillmentMethod = FulfillmentMethod.Pickup,
            SubTotal = 1.00m,
            TaxTotal = 0.10m,
            Total = 1.10m,
            Status = EcommerceOrderStatus.PendingPayment,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Items = []
        };
        await context.EcommerceOrders.AddAsync(otherOrder);
        await context.SaveChangesAsync();

        var response = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{otherOrder.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdateOrderStatus_UserWithNoStore_Returns403()
    {
        var noStoreUserId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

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

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { username = "nostore2", password = "Test123!" });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        var noStoreToken = login.GetProperty("accessToken").GetString()!;

        using var noStoreClient = _factory.CreateClient();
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
    public async Task UpdateOrderStatus_CancelPaidOrder_RefundsStock()
    {
        var createRequest = new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Refund Test",
            CustomerEmail = "refund@test.com",
            FulfillmentMethod = FulfillmentMethod.Pickup
        };
        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", createRequest);
        var createdOrder = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(createdOrder);

        await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{createdOrder.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        var productAfterPay = await _client.GetFromJsonAsync<JsonElement>("/api/products/barcode/7891234567890", JsonOptions);
        Assert.NotNull(productAfterPay.GetProperty("id").GetString());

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

        var productAfterCancel = await _client.GetFromJsonAsync<JsonElement>("/api/products/barcode/7891234567890", JsonOptions);
        Assert.NotNull(productAfterCancel.GetProperty("id").GetString());

        using var scopeAfterCancel = _factory.Services.CreateScope();
        var ctxAfterCancel = scopeAfterCancel.ServiceProvider.GetRequiredService<PosDbContext>();
        var inventoryAfterCancel = await ctxAfterCancel.StoreInventories.FirstAsync(si => si.ProductId == ProductMilkId && si.StoreId == StoreId);
        var stockAfterCancel = inventoryAfterCancel.Stock;
        Assert.Equal(stockAfterPay + 1m, stockAfterCancel);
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

        await context.Stores.AddAsync(new Store
        {
            Id = StoreId,
            Name = "Order Test Store",
            Address = "456 Checkout Rd",
            Subdomain = StoreSubdomain,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        });

        await context.Products.AddRangeAsync(
            new Product
            {
                Id = ProductMilkId,
                Barcode = "7891234567890",
                Name = "Whole Milk 1L",
                CategoryId = DairyCategoryId,
                Price = 3.99m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = ProductBananasId,
                Barcode = "2001234567890",
                Name = "Bananas",
                CategoryId = ProduceCategoryId,
                Price = 1.29m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });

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

        await context.StoreInventories.AddAsync(new StoreInventory
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductMilkId,
            Stock = 100m,
            MinStock = 10,
            UpdatedAt = now
        });

        var cartWithItems = new EcommerceCart
        {
            Id = CartWithItemsId,
            StoreId = StoreId,
            CustomerEmail = "john@example.com",
            SubTotal = 3.99m,
            TaxTotal = 0.40m,
            Total = 4.39m,
            CreatedAt = now,
            UpdatedAt = now,
            Items =
            [
                new EcommerceCartItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = ProductMilkId,
                    ProductName = "Whole Milk 1L",
                    Barcode = "7891234567890",
                    UnitPrice = 3.99m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineSubTotal = 3.99m,
                    LineTaxTotal = 0.40m,
                    LineTotal = 4.39m
                }
            ]
        };

        var cartEmpty = new EcommerceCart
        {
            Id = CartEmptyId,
            StoreId = StoreId,
            CustomerEmail = "empty@example.com",
            SubTotal = 0m,
            TaxTotal = 0m,
            Total = 0m,
            CreatedAt = now,
            UpdatedAt = now,
            Items = []
        };

        await context.EcommerceCarts.AddRangeAsync(cartWithItems, cartEmpty);

        var seededOrder = new EcommerceOrder
        {
            Id = SeededOrderId,
            StoreId = StoreId,
            SourceCartId = CartWithItemsId,
            CustomerName = "Seeded Customer",
            CustomerEmail = "seeded@example.com",
            FulfillmentMethod = FulfillmentMethod.Pickup,
            SubTotal = 3.99m,
            TaxTotal = 0.40m,
            Total = 4.39m,
            Status = EcommerceOrderStatus.PendingPayment,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
            Items =
            [
                new EcommerceOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = ProductMilkId,
                    ProductName = "Whole Milk 1L",
                    Barcode = "7891234567890",
                    UnitPrice = 3.99m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineSubTotal = 3.99m,
                    LineTaxTotal = 0.40m,
                    LineTotal = 4.39m
                }
            ]
        };

        await context.EcommerceOrders.AddAsync(seededOrder);
        await context.SaveChangesAsync();
    }
}
