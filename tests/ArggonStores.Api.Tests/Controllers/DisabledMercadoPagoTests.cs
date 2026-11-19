using System.Net;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Sales;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class DisabledMercadoPagoTests : IClassFixture<PostgreSqlDatabaseFixture<DisabledMercadoPagoTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<DisabledMercadoPagoTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CashierUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    public DisabledMercadoPagoTests(PostgreSqlDatabaseFixture<DisabledMercadoPagoTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PosSettings:MercadoPago:Enabled"] = "false",
                        ["PosSettings:MercadoPago:FallbackEnabled"] = "true"
                    });
                });
            }));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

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
    public async Task CardPayment_WhenMercadoPagoDisabled_Returns503()
    {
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
        var response = await _client.GetAsync("/api/sales/mercadopago-config");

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
        anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        var body = new StringContent("{}", Encoding.UTF8, "application/json");

        var response = await anonymousClient.PostAsync("/api/webhooks/mercadopago", body);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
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

    private async Task SeedTestDataAsync()
    {
        var dairyId = Guid.NewGuid();
        var milkId = Guid.NewGuid();

        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Card Payment Test Store", "123 Card St", "card-test")
            .WithCategory(dairyId, "Dairy")
            .WithCategory(milkId, "Milk", dairyId)
            .WithProduct(ProductId, "7891234567890", "Test Product Card", UnitType.Unit, 0.10m, milkId)
            .WithInventory(StoreId, ProductId, 150m, 10)
            .WithUser(CashierUserId, "cashier1", "Test123!", "Cashier One", UserRole.Cashier, StoreId);

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
