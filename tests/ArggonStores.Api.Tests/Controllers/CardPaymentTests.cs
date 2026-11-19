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
using ArggonStores.Domain.Abstractions;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class CardPaymentTests : IClassFixture<PostgreSqlDatabaseFixture<CardPaymentTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CardPaymentTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Guid StoreId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public CardPaymentTests(PostgreSqlDatabaseFixture<CardPaymentTests> fixture)
    {
        _fixture = fixture;

        var approvedPaymentResponse = JsonSerializer.Serialize(new
        {
            id = 12345678L,
            status = "approved",
            status_detail = "accredited"
        });

        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PosSettings:MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                        ["PosSettings:MercadoPago:PublicKey"] = "TEST_PUBLIC_KEY"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddSingleton(_ => new MercadoPago.Client.Payment.PaymentClient(
                        new StubMercadoPagoPaymentHttpClient(approvedPaymentResponse)));
                });
            }));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);
        await SeedStoreCredentialsAsync();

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
        Assert.Equal("Card", result.Sale.PaymentMethod);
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

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("items", out _), "ModelState errors must mention the Items field");
    }

    [Fact]
    public async Task CardPayment_WithoutAuth_Returns401()
    {
        using var unauthClient = _factory.CreateClient();
        unauthClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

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
        noStoreClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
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
    public async Task CardPayment_WithInactiveProduct_Returns422()
    {
        Guid inactiveProductId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var category = await context.Categories.SingleAsync(c => c.Name == "Milk");
            inactiveProductId = Guid.NewGuid();
            await context.Products.AddAsync(new Product(inactiveProductId, $"9{inactiveProductId:N}"[..13], $"Inactive Card Product {inactiveProductId:N}"[..24], null, UnitType.Unit, 0.10m, category.Id, DateTime.UtcNow, false));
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

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(422, root.GetProperty("status").GetInt32());
        Assert.Equal("Product not found.", root.GetProperty("detail").GetString());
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
            await context.Products.AddAsync(new Product(lowStockProductId, $"8{lowStockProductId:N}"[..13], $"Low Stock Card Product {lowStockProductId:N}"[..24], null, UnitType.Unit, 0.10m, category.Id, DateTime.UtcNow, true));
            await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, lowStockProductId, 3m, 1, DateTime.UtcNow));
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

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Insufficient stock", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Card Payment Test Store", "123 Card St", null, null, null, null, null, null, "card-test", now);
        await context.Stores.AddAsync(store);

        var dairy = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        var milkCategory = new Category { Id = Guid.NewGuid(), Name = "Milk", ParentCategoryId = dairy.Id };
        await context.Categories.AddRangeAsync(dairy, milkCategory);

        var product = new Product(ProductId, "7891234567890", "Test Product Card", null, UnitType.Unit, 0.10m, milkCategory.Id, now, true);
        await context.Products.AddAsync(product);

        var inventory = new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 150m, 10, now);
        await context.StoreInventories.AddAsync(inventory);

        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 3.99m,
            UpdatedAt = now
        });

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

    private async Task SeedStoreCredentialsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var encryptedToken = await protector.EncryptAsync("TEST_ACCESS_TOKEN");

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: encryptedToken,
            publicKey: "TEST_PUBLIC_KEY",
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null,
            authorizedAt: DateTime.UtcNow);

        context.StoreSettings.Add(settings);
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
