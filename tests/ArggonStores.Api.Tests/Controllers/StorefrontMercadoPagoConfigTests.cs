using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for per-store public-key exposure (spec
/// pos-mercadopago-availability — "Payment configuration reports per-store state").
/// The storefront preference response must carry the owning store's own public key and
/// never another store's.
/// </summary>
public class StorefrontMercadoPagoConfigTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontMercadoPagoConfigTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<StorefrontMercadoPagoConfigTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreA = Guid.Parse("AAAA1001-0000-4000-8000-000000000001");
    private static readonly Guid StoreB = Guid.Parse("BBBB1002-0000-4000-8000-000000000002");
    private static readonly Guid OrderAId = Guid.Parse("CCCC1003-0000-4000-8000-000000000003");

    private const string StoreAPublicKey = "APP_USR-PUBLIC_KEY_STORE_A_1111";
    private const string StoreBPublicKey = "APP_USR-PUBLIC_KEY_STORE_B_2222";

    private const string PreferenceResponse = """
        {
          "id": "pref-store-a-1",
          "init_point": "https://www.mercadopago.com.ar/checkout/v1/redirect?pref=pref-store-a-1",
          "sandbox_init_point": "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-store-a-1"
        }
        """;

    public StorefrontMercadoPagoConfigTests(PostgreSqlDatabaseFixture<StorefrontMercadoPagoConfigTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new StorefrontMercadoPagoTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);
        await SeedStoreCredentialsAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task StorefrontPreference_ReturnsOwningStoresPublicKey()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{OrderAId}/payment-preference");
        request.Headers.Add("X-Order-Token", "order-token-A");
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(StoreAPublicKey, root.GetProperty("publicKey").GetString());
        Assert.NotEqual(StoreBPublicKey, root.GetProperty("publicKey").GetString());
    }

    [Fact]
    public async Task StorefrontPreference_UnknownToken_Returns400()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{OrderAId}/payment-preference");
        request.Headers.Add("X-Order-Token", "does-not-exist");
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task SeedStoreCredentialsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var storeASettings = new StoreSettings(Guid.NewGuid(), StoreA);
        storeASettings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync("APP_USR-ACCESS_TOKEN_STORE_A_123"),
            publicKey: StoreAPublicKey,
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);

        var storeBSettings = new StoreSettings(Guid.NewGuid(), StoreB);
        storeBSettings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync("APP_USR-ACCESS_TOKEN_STORE_B_123"),
            publicKey: StoreBPublicKey,
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);

        context.StoreSettings.AddRange(storeASettings, storeBSettings);
        await context.SaveChangesAsync();
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var storeA = new Store(StoreA, "Storefront Store A", "123 Storefront Ave", null, null, null, null, null, null, "storefront-a", now);
        var storeB = new Store(StoreB, "Storefront Store B", "456 Storefront Ave", null, null, null, null, null, null, "storefront-b", now);
        await context.Stores.AddRangeAsync(storeA, storeB);

        var order = new EcommerceOrder(
            OrderAId,
            StoreA,
            Guid.NewGuid(),
            "order-token-A",
            "Storefront Customer",
            "customer@test.com",
            null,
            FulfillmentMethod.Delivery,
            "123 Main St",
            null,
            "Springfield",
            null,
            null,
            null,
            100m,
            10m,
            110m,
            now);

        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();
    }

    private sealed class StubPreferenceHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(201, new Dictionary<string, string>(), content));
        }
    }

    private sealed class StorefrontMercadoPagoTestFactory(string connectionString)
        : IntegrationTestFactory(connectionString)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_ => new MercadoPago.Client.Preference.PreferenceClient(
                    new StubPreferenceHttpClient(PreferenceResponse)));
            });
        }
    }
}
