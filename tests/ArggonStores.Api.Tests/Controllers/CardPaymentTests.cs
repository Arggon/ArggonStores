using System.Net;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class CardPaymentTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Guid StoreId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public CardPaymentTests()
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
                        ["PosSettings:MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                        ["PosSettings:MercadoPago:PublicKey"] = "TEST_PUBLIC_KEY",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"CardPaymentTestDb_{Guid.NewGuid()}";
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

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
        await SeedTestDataAsync(context);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "cashier1",
            Password = "Test123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task CardPayment_WithValidData_Returns200WithSuccessAndSale()
    {
        var request = new CardPaymentRequest
        {
            Token = "card_token_123",
            PaymentMethodId = "visa",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<CardPaymentResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.True(result.Success);
        Assert.NotNull(result.Sale);
        Assert.Equal(12345678L, result.PaymentId);
        Assert.Equal("accredited", result.StatusDetail);
        Assert.Null(result.ErrorMessage);
        Assert.Equal("card", result.Sale.PaymentMethod);
    }

    [Fact]
    public async Task CardPayment_WithValidData_CreatesSaleWithCorrectAmount()
    {
        var request = new CardPaymentRequest
        {
            Token = "card_token_456",
            PaymentMethodId = "master",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<CardPaymentResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.True(result.Success);
        Assert.NotNull(result.Sale);
        Assert.Equal(3.99m, result.Sale.SubTotal);
        Assert.Equal(0.40m, result.Sale.TaxTotal);
        Assert.Equal(4.39m, result.Sale.Total);
        Assert.Equal(0, result.Sale.CashTendered);
        Assert.Equal(0, result.Sale.ChangeGiven);
        Assert.Equal("Completed", result.Sale.Status);
    }

    [Fact]
    public async Task CardPayment_WithEmptyItems_Returns400()
    {
        var request = new CardPaymentRequest
        {
            Token = "card_token_789",
            PaymentMethodId = "visa",
            Installments = 1,
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items = []
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<CardPaymentResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Equal("At least one item is required.", result.ErrorMessage);
    }

    [Fact]
    public async Task CardPayment_WithoutAuth_Returns401()
    {
        using var unauthClient = _factory.CreateClient();

        var request = new CardPaymentRequest
        {
            Token = "card_token",
            PaymentMethodId = "visa",
            Installments = 1,
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await unauthClient.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CardPayment_UserWithoutStore_Returns403()
    {
        var username = $"cashier-no-store-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            await context.Users.AddAsync(new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                FullName = "Cashier Without Store",
                Role = UserRole.Cashier,
                StoreId = null,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        using var noStoreClient = _factory.CreateClient();
        var loginResponse = await noStoreClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = username,
            Password = "Test123!"
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        noStoreClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var request = new CardPaymentRequest
        {
            Token = "card_token",
            PaymentMethodId = "visa",
            Installments = 1,
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await noStoreClient.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CardPayment_WithInactiveProduct_Returns400()
    {
        Guid inactiveProductId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var category = await context.Categories.SingleAsync(c => c.Name == "Milk");
            inactiveProductId = Guid.NewGuid();
            await context.Products.AddAsync(new Product
            {
                Id = inactiveProductId,
                Barcode = $"9{inactiveProductId:N}"[..13],
                Name = $"Inactive Card Product {inactiveProductId:N}"[..24],
                CategoryId = category.Id,
                Price = 1.00m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        var request = new CardPaymentRequest
        {
            Token = "card_token",
            PaymentMethodId = "visa",
            Installments = 1,
            Amount = 1.00m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = inactiveProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<CardPaymentResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.Success);
    }

    [Fact]
    public async Task CardPayment_WithInsufficientStock_Returns400()
    {
        Guid lowStockProductId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var category = await context.Categories.SingleAsync(c => c.Name == "Milk");
            lowStockProductId = Guid.NewGuid();
            await context.Products.AddAsync(new Product
            {
                Id = lowStockProductId,
                Barcode = $"8{lowStockProductId:N}"[..13],
                Name = $"Low Stock Card Product {lowStockProductId:N}"[..24],
                CategoryId = category.Id,
                Price = 1.00m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            await context.StoreInventories.AddAsync(new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = lowStockProductId,
                Stock = 3m,
                MinStock = 1,
                UpdatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        var request = new CardPaymentRequest
        {
            Token = "card_token",
            PaymentMethodId = "visa",
            Installments = 1,
            Amount = 1.00m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = lowStockProductId,
                    Quantity = 10m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<CardPaymentResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Contains("Insufficient stock", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store
        {
            Id = StoreId,
            Name = "Card Payment Test Store",
            Address = "123 Card St",
            Subdomain = "card-test",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        await context.Stores.AddAsync(store);

        var dairy = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        var milkCategory = new Category { Id = Guid.NewGuid(), Name = "Milk", ParentCategoryId = dairy.Id };
        await context.Categories.AddRangeAsync(dairy, milkCategory);

        var product = new Product
        {
            Id = ProductId,
            Barcode = "7891234567890",
            Name = "Test Product Card",
            CategoryId = milkCategory.Id,
            Price = 3.99m,
            UnitType = UnitType.Unit,
            TaxRate = 0.10m,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        await context.Products.AddAsync(product);

        var inventory = new StoreInventory
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Stock = 150m,
            MinStock = 10,
            UpdatedAt = now
        };
        await context.StoreInventories.AddAsync(inventory);

        var cashier = new User
        {
            Id = CashierUserId,
            Username = "cashier1",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Cashier One",
            Role = UserRole.Cashier,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        };
        await context.Users.AddAsync(cashier);

        await context.SaveChangesAsync();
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
