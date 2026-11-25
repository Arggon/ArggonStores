using System.Net;
using System.Security.Cryptography;
using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class WebhookRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<WebhookRateLimitTests>>, IAsyncLifetime
{
    private const string TestWebhookSecret = "webhook_rate_limit_secret_key_123";

    private readonly PostgreSqlDatabaseFixture<WebhookRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("cccccccc-1111-1111-1111-111111111111");

    private const int PermitLimit = 2;

    public WebhookRateLimitTests(PostgreSqlDatabaseFixture<WebhookRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Webhook:PermitLimit"] = PermitLimit.ToString(),
                        ["RateLimiting:Webhook:WindowSeconds"] = "60"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedStoreCredentialsAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Webhook_LegitimateRetries_StaysWithinBudget_Returns200()
    {
        for (var i = 0; i < PermitLimit; i++)
        {
            var response = await SendSignedWebhookAsync("203.0.113.50", paymentId: "9001");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Webhook_RateLimit_Returns429WithRetryAfter()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= PermitLimit; i++)
        {
            var response = await SendSignedWebhookAsync("203.0.113.51", paymentId: $"9002-{i}");
            if (i < PermitLimit)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else
            {
                limited = response;
            }
        }

        Assert.NotNull(limited);
        await RateLimitAssertions.AssertTooManyRequestsAsync(limited!, assertErrorField: true);
    }

    [Fact]
    public async Task Webhook_RateLimit_PartitionsByClientIp()
    {
        for (var i = 0; i <= PermitLimit; i++)
        {
            var response = await SendSignedWebhookAsync("203.0.113.52", paymentId: $"9003-{i}");
            if (i < PermitLimit)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            }
        }

        var otherIpResponse = await SendSignedWebhookAsync("203.0.113.53", paymentId: "9004");
        Assert.Equal(HttpStatusCode.OK, otherIpResponse.StatusCode);

        var sameIpResponse = await SendSignedWebhookAsync("203.0.113.52", paymentId: "9005");
        Assert.Equal(HttpStatusCode.TooManyRequests, sameIpResponse.StatusCode);
    }

    [Fact]
    public async Task Webhook_UnauthenticatedRequests_AreRateLimited()
    {
        for (var i = 0; i < PermitLimit; i++)
        {
            var response = await SendUnsignedWebhookAsync("203.0.113.54", paymentId: $"9006-{i}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        var limited = await SendUnsignedWebhookAsync("203.0.113.54", paymentId: "9006-over");
        await RateLimitAssertions.AssertTooManyRequestsAsync(limited, assertErrorField: true);
    }

    private Task<HttpResponseMessage> SendUnsignedWebhookAsync(string clientIp, string paymentId)
    {
        var body = $"{{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{{\"id\":\"{paymentId}\"}}}}";
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/webhooks/mercadopago?data.id={paymentId}&cliente={StoreId}")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Forwarded-For", clientIp);

        return _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendSignedWebhookAsync(string clientIp, string paymentId)
    {
        var body = $"{{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{{\"id\":\"{paymentId}\"}}}}";
        var (ts, signature) = ComputeSignature(body, dataId: paymentId);

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/webhooks/mercadopago?data.id={paymentId}&cliente={StoreId}")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", $"req-{paymentId}");
        request.Headers.Add("X-Forwarded-For", clientIp);

        return await _client.SendAsync(request);
    }

    private static (string ts, string signature) ComputeSignature(string rawBody, string dataId)
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var requestId = $"req-{dataId}";

        var parts = new List<string>
        {
            $"id:{dataId.ToLowerInvariant()}",
            $"request-id:{requestId}",
            $"ts:{ts}"
        };

        var manifest = string.Join(';', parts) + ";";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestWebhookSecret));
        var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest)))
            .ToLowerInvariant();

        return (ts, signature);
    }

    private async Task SeedStoreCredentialsAsync()
    {
        await using var context = _fixture.CreateContext();

        var store = new Store(
            StoreId,
            "Webhook Rate Limit Store",
            "1 Rate Limit Ave",
            null, null, null, null, null, null,
            "webhook-ratelimit",
            DateTime.UtcNow);
        await context.Stores.AddAsync(store);

        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync("TEST_ACCESS_TOKEN"),
            publicKey: "TEST_PUBLIC_KEY",
            webhookSecretEncrypted: await protector.EncryptAsync(TestWebhookSecret),
            mode: "sandbox",
            collectorId: "123456789",
            userId: "987654321",
            refreshTokenEncrypted: null);

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }
}
