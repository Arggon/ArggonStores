using System.Net;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

public class DisabledMercadoPagoTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public DisabledMercadoPagoTests()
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
                        ["PosSettings:MercadoPago:Enabled"] = "false",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"DisabledMercadoPagoTestDb_{Guid.NewGuid()}";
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
    public async Task CardPayment_WhenMercadoPagoDisabled_Returns503()
    {
        var request = new CardPaymentRequest
        {
            Token = "card_token",
            PaymentMethodId = "visa",
            Installments = 1,
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items = []
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task PaymentPreference_WhenMercadoPagoDisabled_Returns503()
    {
        var request = new PaymentPreferenceRequest
        {
            Amount = 3.99m,
            ExternalReference = "ext-ref-123"
        };

        var response = await _client.PostAsJsonAsync("/api/sales/payment-preference", request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task MercadoPagoConfig_WhenDisabled_Returns200WithEnabledFalse()
    {
        using var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/sales/mercadopago-config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var config = await response.Content.ReadFromJsonAsync<MercadoPagoConfig>();
        Assert.NotNull(config);
        Assert.False(config.Enabled);
        Assert.Equal(string.Empty, config.PublicKey);
    }

    [Fact]
    public async Task Webhook_WhenMercadoPagoDisabled_Returns503()
    {
        using var anonymousClient = _factory.CreateClient();
        var body = new StringContent("{}", Encoding.UTF8, "application/json");

        var response = await anonymousClient.PostAsync("/api/webhooks/mercadopago", body);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task HealthReady_WhenMercadoPagoDisabled_IsHealthy()
    {
        var response = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("entries").GetProperty("mercado_pago").GetProperty("status").GetString());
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
}
