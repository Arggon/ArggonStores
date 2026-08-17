using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class StockMutationBumpsVersionTests : IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ManagerUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid CategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid ProductId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid CartId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private const string StoreSubdomain = "stock-version-store";

    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StockMutationBumpsVersionTests()
    {
        var approvedPaymentResponse = JsonSerializer.Serialize(new
        {
            id = 12345678L,
            status = "approved",
            status_detail = "accredited"
        });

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
                        ["PosSettings:MercadoPago:Enabled"] = "true",
                        ["PosSettings:MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                        ["PosSettings:MercadoPago:PublicKey"] = "TEST_PUBLIC_KEY",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"StockMutationVersionTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));

                    services.AddSingleton(_ => new MercadoPago.Client.Payment.PaymentClient(
                        new StubMercadoPagoPaymentHttpClient(approvedPaymentResponse)));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        SetManagerAuth();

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
    public async Task CreateSale_CashSale_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task CreateSale_CardPayment_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", new CardPaymentRequest
        {
            Token = "card_token_123",
            PaymentMethodId = "visa",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 10.00m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CardPaymentResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.True(result!.Success);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task VoidSale_BumpsStockVersion()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/sales", new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            CashTendered = 100m,
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var sale = await createResponse.Content.ReadFromJsonAsync<SaleResponse>(JsonOptions);
        Assert.NotNull(sale);

        var before = await GetStockVersionAsync();

        var voidResponse = await _client.PostAsync($"/api/sales/{sale!.Id}/void", null);
        Assert.Equal(HttpStatusCode.OK, voidResponse.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task UpdateInventory_BumpsStockVersion()
    {
        var before = await GetStockVersionAsync();

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreId}/inventory/{ProductId}",
            new UpdateInventoryDto { Stock = 80, MinStock = 5 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_BumpsStockVersion()
    {
        using var anonymousClient = _factory.CreateClient();
        var createResponse = await anonymousClient.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={StoreSubdomain}",
            new CreateOrderRequest
            {
                CartId = CartId,
                CustomerName = "Stock Version Buyer",
                CustomerEmail = "buyer@test.com",
                FulfillmentMethod = "Pickup"
            });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var order = await createResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        var before = await GetStockVersionAsync();

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var after = await GetStockVersionAsync();
        Assert.NotEqual(before, after);
    }

    private async Task<string> GetStockVersionAsync()
    {
        var response = await _client.GetAsync($"/api/stores/{StoreId}/version");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);
        Assert.NotNull(body);
        return body!.StockVersion;
    }

    private void SetManagerAuth()
    {
        var token = GenerateTestToken(ManagerUserId, "Manager");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new("StoreId", StoreId.ToString()),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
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

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var category = new Category
        {
            Id = CategoryId,
            Name = "Stock Version Category"
        };

        var store = new Store(StoreId, "Stock Version Test Store", "789 Version Ave", null, null, null, null, null, null, StoreSubdomain, now);

        var manager = new User
        {
            Id = ManagerUserId,
            Username = "stock-version-manager",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Stock Version Manager",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        };

        var product = new Product(ProductId, "7891234567890", "Stock Version Product", null, UnitType.Unit, 0.10m, CategoryId, now, true);

        var storeProduct = new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            AddedAt = now,
            IsActive = true
        };

        var inventory = new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 10, now);

        var price = new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 10.00m,
            UpdatedAt = now
        };

        var cart = new EcommerceCart(CartId, StoreId, now, "buyer@test.com", 10.00m, 1.00m, 11.00m, now)
        {
            Items =
            [
                new EcommerceCartItem(Guid.NewGuid(), ProductId, "Stock Version Product", "7891234567890", 10.00m, 1m, 0.10m, 10.00m, 1.00m, 11.00m)
            ]
        };

        await context.Categories.AddAsync(category);
        await context.Stores.AddAsync(store);
        await context.Users.AddAsync(manager);
        await context.Products.AddAsync(product);
        await context.StoreProducts.AddAsync(storeProduct);
        await context.StoreInventories.AddAsync(inventory);
        await context.StoreProductPrices.AddAsync(price);
        await context.EcommerceCarts.AddAsync(cart);
        await context.SaveChangesAsync();

        await context.CashShifts.AddAsync(new CashShift
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            CashierId = ManagerUserId,
            OpenedAt = now,
            OpeningBalance = 100m,
            ExpectedBalance = 100m,
            Status = CashShiftStatus.Open,
            Notes = "Seeded for tests"
        });
        await context.SaveChangesAsync();
    }

    private sealed class StockVersionResponse
    {
        public string StockVersion { get; set; } = null!;
    }

    private sealed class StubMercadoPagoPaymentHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(201, new Dictionary<string, string>(), content));
        }
    }
}
