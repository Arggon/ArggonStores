using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class MultiTenantIsolationTests : IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid StoreAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid StoreBUserId = Guid.Parse("22222222-bbbb-bbbb-bbbb-222222222222");
    private static readonly Guid UserWithoutStoreId = Guid.Parse("33333333-cccc-cccc-cccc-333333333333");
    private static readonly Guid ProductAId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid ProductBId = Guid.Parse("55555555-bbbb-bbbb-bbbb-555555555555");

    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public MultiTenantIsolationTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_Minimum",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"MultiTenantIsolationDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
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
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetProducts_StoreAUser_SeesOnlyStoreAProducts()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(ProductAId, result.Items[0].Id);
        Assert.Equal("Product A1", result.Items[0].Name);
        Assert.DoesNotContain(result.Items, item => item.Id == ProductBId || item.Name == "Product B1");
    }

    [Fact]
    public async Task GetProducts_StoreBUser_SeesOnlyStoreBProducts()
    {
        SetAuthorization(StoreBUserId);

        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(ProductBId, result.Items[0].Id);
        Assert.Equal("Product B1", result.Items[0].Name);
        Assert.DoesNotContain(result.Items, item => item.Id == ProductAId || item.Name == "Product A1");
    }

    [Fact]
    public async Task GetProducts_UserWithoutStore_ReturnsForbid()
    {
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetSales_StoreAUser_SeesOnlyStoreASales()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/sales");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<SaleResponse>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("SALE-A-001", result.Items[0].ReceiptNumber);
        Assert.Equal(11.00m, result.Items[0].Total);
        Assert.DoesNotContain(result.Items, item => item.ReceiptNumber == "SALE-B-001");
    }

    [Fact]
    public async Task GetStats_StoreAUser_SeesOnlyStoreAStats()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/sales/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<SalesStatsResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(11.00m, result.TotalRevenue);
        Assert.Equal(1, result.TransactionCount);
        Assert.Equal(11.00m, result.AverageSale);
        Assert.Equal(0, result.LowStockCount);
    }

    [Fact]
    public async Task GetStats_UserWithoutStore_ReturnsForbid()
    {
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync("/api/sales/stats");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetOrders_StoreAUser_SeesOnlyStoreAOrders()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/storefront/orders");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<EcommerceOrderDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("Alice Store A", result.Items[0].CustomerName);
        Assert.Equal("Paid", result.Items[0].Status);
        Assert.Single(result.Items[0].Items);
        Assert.Equal(ProductAId, result.Items[0].Items[0].ProductId);
        Assert.DoesNotContain(result.Items, item => item.CustomerName == "Bob Store B");
    }

    private void SetAuthorization(Guid userId, string role = "Manager")
    {
        var token = GenerateTestToken(userId, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_Minimum";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim("UserId", userId.ToString()),
            new Claim("Username", $"test-{userId:N}"),
            new Claim(ClaimTypes.Role, role),
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var category = new Category
        {
            Id = Guid.Parse("66666666-6666-6666-6666-666666666666"),
            Name = "Test Category"
        };

        var storeA = new Store
        {
            Id = StoreAId,
            Name = "Store A",
            Address = "123 Store A Ave",
            Subdomain = "store-a",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var storeB = new Store
        {
            Id = StoreBId,
            Name = "Store B",
            Address = "456 Store B Blvd",
            Subdomain = "store-b",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var userA = new User
        {
            Id = StoreAUserId,
            Username = "manager-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager A",
            Role = UserRole.Manager,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = now
        };

        var userB = new User
        {
            Id = StoreBUserId,
            Username = "manager-b",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager B",
            Role = UserRole.Manager,
            StoreId = StoreBId,
            IsActive = true,
            CreatedAt = now
        };

        var userWithoutStore = new User
        {
            Id = UserWithoutStoreId,
            Username = "manager-no-store",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager Without Store",
            Role = UserRole.Manager,
            StoreId = null,
            IsActive = true,
            CreatedAt = now
        };

        var productA = new Product
        {
            Id = ProductAId,
            Barcode = "9000000000001",
            Name = "Product A1",
            CategoryId = category.Id,
            Price = 10.00m,
            Stock = 20m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var productB = new Product
        {
            Id = ProductBId,
            Barcode = "9000000000002",
            Name = "Product B1",
            CategoryId = category.Id,
            Price = 15.00m,
            Stock = 25m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var storeProductA = new StoreProduct
        {
            Id = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777777"),
            StoreId = StoreAId,
            ProductId = ProductAId,
            AddedAt = now,
            IsActive = true
        };

        var storeProductB = new StoreProduct
        {
            Id = Guid.Parse("88888888-bbbb-bbbb-bbbb-888888888888"),
            StoreId = StoreBId,
            ProductId = ProductBId,
            AddedAt = now,
            IsActive = true
        };

        var saleA = new Sale
        {
            Id = Guid.Parse("99999999-aaaa-aaaa-aaaa-999999999999"),
            StoreId = StoreAId,
            ExternalId = Guid.Parse("aaaaaaaa-1111-1111-1111-aaaaaaaa1111"),
            ReceiptNumber = "SALE-A-001",
            CashierId = StoreAUserId,
            CashierName = "Manager A",
            SubTotal = 10.00m,
            TaxTotal = 1.00m,
            Total = 11.00m,
            CashTendered = 20.00m,
            ChangeGiven = 9.00m,
            Status = SaleStatus.Completed,
            CreatedAt = now.AddMinutes(-10),
            Items =
            [
                new SaleItem
                {
                    Id = Guid.Parse("10101010-aaaa-aaaa-aaaa-101010101010"),
                    ProductId = ProductAId,
                    ProductName = "Product A1",
                    Barcode = "9000000000001",
                    UnitPrice = 10.00m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineTotal = 10.00m
                }
            ]
        };

        var saleB = new Sale
        {
            Id = Guid.Parse("99999999-bbbb-bbbb-bbbb-999999999999"),
            StoreId = StoreBId,
            ExternalId = Guid.Parse("bbbbbbbb-2222-2222-2222-bbbbbbbb2222"),
            ReceiptNumber = "SALE-B-001",
            CashierId = StoreBUserId,
            CashierName = "Manager B",
            SubTotal = 15.00m,
            TaxTotal = 1.50m,
            Total = 16.50m,
            CashTendered = 20.00m,
            ChangeGiven = 3.50m,
            Status = SaleStatus.Completed,
            CreatedAt = now.AddMinutes(-5),
            Items =
            [
                new SaleItem
                {
                    Id = Guid.Parse("20202020-bbbb-bbbb-bbbb-202020202020"),
                    ProductId = ProductBId,
                    ProductName = "Product B1",
                    Barcode = "9000000000002",
                    UnitPrice = 15.00m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineTotal = 15.00m
                }
            ]
        };

        var orderA = new EcommerceOrder
        {
            Id = Guid.Parse("abababab-aaaa-aaaa-aaaa-abababababab"),
            StoreId = StoreAId,
            SourceCartId = Guid.Parse("cdcdcdcd-aaaa-aaaa-aaaa-cdcdcdcdcdcd"),
            OrderToken = "store-a-order-token",
            CustomerName = "Alice Store A",
            CustomerEmail = "alice@store-a.test",
            FulfillmentMethod = FulfillmentMethod.Pickup,
            SubTotal = 10.00m,
            TaxTotal = 1.00m,
            Total = 11.00m,
            Status = EcommerceOrderStatus.Paid,
            PaymentStatus = PaymentStatus.Paid,
            CreatedAt = now.AddMinutes(-20),
            UpdatedAt = now.AddMinutes(-15),
            PaidAt = now.AddMinutes(-15),
            Items =
            [
                new EcommerceOrderItem
                {
                    Id = Guid.Parse("30303030-aaaa-aaaa-aaaa-303030303030"),
                    ProductId = ProductAId,
                    ProductName = "Product A1",
                    Barcode = "9000000000001",
                    UnitPrice = 10.00m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineSubTotal = 10.00m,
                    LineTaxTotal = 1.00m,
                    LineTotal = 11.00m
                }
            ],
            PaymentTransactions =
            [
                new PaymentTransaction
                {
                    Id = Guid.Parse("40404040-aaaa-aaaa-aaaa-404040404040"),
                    Provider = "MercadoPago",
                    Amount = 11.00m,
                    Status = PaymentStatus.Paid,
                    CreatedAt = now.AddMinutes(-20),
                    CompletedAt = now.AddMinutes(-15)
                }
            ]
        };

        var orderB = new EcommerceOrder
        {
            Id = Guid.Parse("abababab-bbbb-bbbb-bbbb-abababababab"),
            StoreId = StoreBId,
            SourceCartId = Guid.Parse("cdcdcdcd-bbbb-bbbb-bbbb-cdcdcdcdcdcd"),
            OrderToken = "store-b-order-token",
            CustomerName = "Bob Store B",
            CustomerEmail = "bob@store-b.test",
            FulfillmentMethod = FulfillmentMethod.Delivery,
            ShippingAddressLine1 = "456 Store B Blvd",
            City = "Test City",
            PostalCode = "12345",
            SubTotal = 15.00m,
            TaxTotal = 1.50m,
            Total = 16.50m,
            Status = EcommerceOrderStatus.PendingPayment,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = now.AddMinutes(-12),
            UpdatedAt = now.AddMinutes(-12),
            Items =
            [
                new EcommerceOrderItem
                {
                    Id = Guid.Parse("50505050-bbbb-bbbb-bbbb-505050505050"),
                    ProductId = ProductBId,
                    ProductName = "Product B1",
                    Barcode = "9000000000002",
                    UnitPrice = 15.00m,
                    Quantity = 1m,
                    TaxRate = 0.10m,
                    LineSubTotal = 15.00m,
                    LineTaxTotal = 1.50m,
                    LineTotal = 16.50m
                }
            ],
            PaymentTransactions =
            [
                new PaymentTransaction
                {
                    Id = Guid.Parse("60606060-bbbb-bbbb-bbbb-606060606060"),
                    Provider = "MercadoPago",
                    Amount = 16.50m,
                    Status = PaymentStatus.Pending,
                    CreatedAt = now.AddMinutes(-12)
                }
            ]
        };

        await context.Categories.AddAsync(category);
        await context.Stores.AddRangeAsync(storeA, storeB);
        await context.Users.AddRangeAsync(userA, userB, userWithoutStore);
        await context.Products.AddRangeAsync(productA, productB);
        await context.StoreProducts.AddRangeAsync(storeProductA, storeProductB);
        await context.Sales.AddRangeAsync(saleA, saleB);
        await context.EcommerceOrders.AddRangeAsync(orderA, orderB);
        await context.SaveChangesAsync();
    }
}
