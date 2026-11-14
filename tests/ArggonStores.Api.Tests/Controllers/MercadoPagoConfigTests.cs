using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoConfigTests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoConfigTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<MercadoPagoConfigTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("AAAA4A44-4A44-4A44-4A44-4A4444444444");
    private static readonly Guid CashierUserId = Guid.Parse("BBBB4B44-4B44-4B44-4B44-4B4444444444");

    private const string TestPublicKey = "APP_USR-TEST_PUBLIC_KEY_12345";
    private const string TestAccessToken = "APP_USR-TEST_ACCESS_TOKEN_12345";

    public MercadoPagoConfigTests(PostgreSqlDatabaseFixture<MercadoPagoConfigTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedStoreAndCashierAsync();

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
    public async Task GetMercadoPagoConfig_WithoutAuth_ReturnsUnauthorized()
    {
        using var anonymousClient = _factory.CreateClient();
        anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        var response = await anonymousClient.GetAsync("/api/sales/mercadopago-config");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetMercadoPagoConfig_WhenStoreNotConfigured_Returns200WithEnabledFalse()
    {
        var response = await _client.GetAsync("/api/sales/mercadopago-config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var config = await response.Content.ReadFromJsonAsync<MercadoPagoConfig>();
        Assert.NotNull(config);
        Assert.False(config.Enabled);
        Assert.Equal(string.Empty, config.PublicKey);
    }

    [Fact]
    public async Task GetMercadoPagoConfig_WhenStoreConfigured_Returns200WithStorePublicKey()
    {
        await ConfigureStoreCredentialsAsync();

        var response = await _client.GetAsync("/api/sales/mercadopago-config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var config = await response.Content.ReadFromJsonAsync<MercadoPagoConfig>();
        Assert.NotNull(config);
        Assert.True(config.Enabled);
        Assert.Equal(TestPublicKey, config.PublicKey);
    }

    private async Task SeedStoreAndCashierAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(StoreId, "MercadoPago Config Test Store", "456 Config St", "config-test")
            .WithUser(CashierUserId, "cashier1", "Test123!", "Cashier One", UserRole.Cashier, StoreId);

        await builder.SaveAsync(_fixture.ConnectionString);
    }

    private async Task ConfigureStoreCredentialsAsync()
    {
        await using var context = _fixture.CreateContext();
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var encryptedToken = await protector.EncryptAsync(TestAccessToken);

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: encryptedToken,
            publicKey: TestPublicKey,
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null,
            authorizedAt: DateTime.UtcNow);

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }
}
