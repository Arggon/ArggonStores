using System.Net;
using System.Net.Http.Json;
using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the chained storefront payment-preference rate limit
/// (spec storefront-order-rate-limiting — "Storefront payment preference rate
/// limited per order token"): a validated order token gets its own sliding-window
/// partition (~10/min) chained with the per-IP fixed window (~30/15min); without
/// a validated token only the IP partition applies.
/// Each test builds its own <see cref="WebApplicationFactory{TEntryPoint}"/> so the
/// token/IP limits can be tuned independently per scenario. Distinct client IPs
/// and order tokens per test avoid interference with the (per-process, in-memory)
/// rate limiter partitions of other tests.
/// </summary>
public class StorefrontPaymentPreferenceRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontPaymentPreferenceRateLimitTests>>
{
    private readonly PostgreSqlDatabaseFixture<StorefrontPaymentPreferenceRateLimitTests> _fixture;

    private static readonly Guid StoreId = Guid.Parse("AAAA2001-0000-4000-8000-000000000001");
    private static readonly Guid OrderValid1Id = Guid.Parse("CCCC2002-0000-4000-8000-000000000002");
    private static readonly Guid OrderValid2Id = Guid.Parse("CCCC2003-0000-4000-8000-000000000003");
    private static readonly Guid OrderLimitId = Guid.Parse("CCCC2004-0000-4000-8000-000000000004");

    // One token per test: token partitions are process-wide, so reusing a token
    // across tests would leak consumed permits between them.
    private const string TokenValid1 = "order-token-ratelimit-valid-1";
    private const string TokenValid2 = "order-token-ratelimit-valid-2";
    private const string TokenLimit = "order-token-ratelimit-limit";

    private const string PreferenceResponse = """
        {
          "id": "pref-rate-limit-1",
          "init_point": "https://www.mercadopago.com.ar/checkout/v1/redirect?pref=pref-rate-limit-1",
          "sandbox_init_point": "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-rate-limit-1"
        }
        """;

    private const int TokenPermitLimit = 2;

    public StorefrontPaymentPreferenceRateLimitTests(PostgreSqlDatabaseFixture<StorefrontPaymentPreferenceRateLimitTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ValidTokens_SameIp_PartitionIndependently()
    {
        const string ip = "203.0.114.50";
        using var factory = await CreateFactoryAsync(tokenPermits: TokenPermitLimit, ipPermits: 100);
        using var client = factory.CreateClient();

        // Exhaust order 1's token partition (2 permits).
        Assert.Equal(HttpStatusCode.OK, (await SendPaymentPreferenceAsync(client, OrderValid1Id, TokenValid1, ip)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendPaymentPreferenceAsync(client, OrderValid1Id, TokenValid1, ip)).StatusCode);

        // A different valid token on the same IP has its own partition.
        Assert.Equal(HttpStatusCode.OK, (await SendPaymentPreferenceAsync(client, OrderValid2Id, TokenValid2, ip)).StatusCode);

        // Order 1's partition is exhausted.
        var limited = await SendPaymentPreferenceAsync(client, OrderValid1Id, TokenValid1, ip);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task InvalidToken_PartitionsByIp_AndEndpointStillRejects()
    {
        const string ip = "203.0.114.51";
        const string otherIp = "203.0.114.52";
        using var factory = await CreateFactoryAsync(tokenPermits: 1000, ipPermits: 2);
        using var client = factory.CreateClient();

        // Invalid tokens are rejected by the endpoint (400) but still consume the IP partition.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendPaymentPreferenceAsync(client, OrderValid1Id, "does-not-exist", ip)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendPaymentPreferenceAsync(client, OrderValid1Id, "does-not-exist", ip)).StatusCode);

        // IP partition exhausted: the next request gets 429 regardless of the token.
        var noToken = await SendPaymentPreferenceAsync(client, OrderValid1Id, token: null, ip);
        Assert.Equal(HttpStatusCode.TooManyRequests, noToken.StatusCode);
        Assert.True(noToken.Headers.Contains("Retry-After"), "429 response must include Retry-After header");
        Assert.InRange(int.Parse(noToken.Headers.GetValues("Retry-After").First()), 1, 15 * 60);

        // A different client IP has its own partition and is only rejected by the endpoint.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendPaymentPreferenceAsync(client, OrderValid1Id, "does-not-exist", otherIp)).StatusCode);
    }

    [Fact]
    public async Task TokenLimitExceeded_Returns429WithRetryAfterAndErrorBody()
    {
        const string ip = "203.0.114.53";
        using var factory = await CreateFactoryAsync(tokenPermits: TokenPermitLimit, ipPermits: 100);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await SendPaymentPreferenceAsync(client, OrderLimitId, TokenLimit, ip)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendPaymentPreferenceAsync(client, OrderLimitId, TokenLimit, ip)).StatusCode);

        var limited = await SendPaymentPreferenceAsync(client, OrderLimitId, TokenLimit, ip);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

        var retryAfterValue = limited.Headers.GetValues("Retry-After").First();
        Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
            $"Retry-After must be a positive integer, got '{retryAfterValue}'");
        Assert.InRange(retryAfterSeconds, 1, 60);

        var body = await limited.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
        Assert.NotNull(body);
        Assert.True(body!.ContainsKey("error"), "429 response must include error field");
        Assert.True(body.ContainsKey("retryAfter"), "429 response must include retryAfter field");
    }

    [Fact]
    public async Task IpWindowRejection_ReportsIpWindowNotTokenWindow()
    {
        const string ip = "203.0.114.55";
        using var factory = await CreateFactoryAsync(tokenPermits: 1_000, ipPermits: 1, ipWindowMinutes: 2);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await SendPaymentPreferenceAsync(client, OrderValid1Id, TokenValid1, ip)).StatusCode);

        // The IP limiter (fixed, 2-minute window) rejects while the token window
        // (60s sliding) still has budget: Retry-After must come from the
        // rejecting IP limiter's lease (~120s), not the 60s token-window
        // fallback used when a lease carries no metadata (task-issue-39 finding 4).
        var limited = await SendPaymentPreferenceAsync(client, OrderValid1Id, TokenValid1, ip);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);

        var retryAfterValue = limited.Headers.GetValues("Retry-After").First();
        Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
            $"Retry-After must be a positive integer, got '{retryAfterValue}'");
        Assert.InRange(retryAfterSeconds, 61, 120);
    }

    private async Task<HttpResponseMessage> SendPaymentPreferenceAsync(
        HttpClient client, Guid orderId, string? token, string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{orderId}/payment-preference");
        request.Headers.Add("X-Forwarded-For", clientIp);
        if (token is not null)
        {
            request.Headers.Add("X-Order-Token", token);
        }
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        return await client.SendAsync(request);
    }

    private async Task<WebApplicationFactory<Program>> CreateFactoryAsync(int tokenPermits, int ipPermits, int ipWindowMinutes = 15)
    {
        await _fixture.ResetDatabaseAsync();
        await using (var context = _fixture.CreateContext())
        {
            await SeedTestDataAsync(context);
        }

        var factory = new StorefrontPaymentPreferenceTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:StorefrontPaymentPreference:Token:PermitLimit"] = tokenPermits.ToString(),
                        ["RateLimiting:StorefrontPaymentPreference:Token:WindowSeconds"] = "60",
                        ["RateLimiting:StorefrontPaymentPreference:Ip:PermitLimit"] = ipPermits.ToString(),
                        ["RateLimiting:StorefrontPaymentPreference:Ip:WindowMinutes"] = ipWindowMinutes.ToString()
                    });
                });
            });

        await SeedStoreCredentialsAsync(factory);
        return factory;
    }

    private async Task SeedStoreCredentialsAsync(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var storeSettings = new StoreSettings(Guid.NewGuid(), StoreId);
        storeSettings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync("APP_USR-ACCESS_TOKEN_RATE_LIMIT_123"),
            publicKey: "APP_USR-PUBLIC_KEY_RATE_LIMIT",
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);

        context.StoreSettings.Add(storeSettings);
        await context.SaveChangesAsync();
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Rate Limit Store", "1 Rate Limit Ave", null, null, null, null, null, null, "payment-preference-ratelimit", now);
        await context.Stores.AddAsync(store);

        await context.EcommerceOrders.AddRangeAsync(
            CreateOrder(OrderValid1Id, TokenValid1, "Rate Limit Customer 1", "customer-1@test.com", now),
            CreateOrder(OrderValid2Id, TokenValid2, "Rate Limit Customer 2", "customer-2@test.com", now),
            CreateOrder(OrderLimitId, TokenLimit, "Rate Limit Customer 3", "customer-3@test.com", now));

        await context.SaveChangesAsync();
    }

    private static EcommerceOrder CreateOrder(
        Guid id, string token, string customerName, string customerEmail, DateTime now) => new(
            id,
            StoreId,
            Guid.NewGuid(),
            token,
            customerName,
            customerEmail,
            null,
            FulfillmentMethod.Delivery,
            "1 Main St",
            null,
            "Springfield",
            null,
            null,
            null,
            100m,
            10m,
            110m,
            now);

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

    private sealed class StorefrontPaymentPreferenceTestFactory(string connectionString)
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
