using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.Controllers;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoWebhookTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestWebhookSecret = "test_webhook_secret_key_123";

    private static readonly Guid OrderId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ProductId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    public MercadoPagoWebhookTests()
    {
        var orderIdStr = OrderId.ToString();
        var paymentResponse = JsonSerializer.Serialize(new
        {
            id = 54321L,
            external_reference = orderIdStr,
            status = "approved"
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
                        ["PosSettings:MercadoPago:WebhookSecret"] = TestWebhookSecret,
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"MercadoPagoWebhookTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));

                    services.AddSingleton(_ => new MercadoPago.Client.Payment.PaymentClient(
                        new StubWebhookHttpClient(paymentResponse)));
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
    public async Task Webhook_WithoutWebhookSecret_Returns503()
    {
        using var factoryWithoutSecret = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "test",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });
                builder.ConfigureServices(services =>
                {
                    var dbName = $"WebhookNoSecretDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });

        using var client = factoryWithoutSecret.CreateClient();
        var body = new StringContent("{}", Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/webhooks/mercadopago", body);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithoutSignature_Returns403()
    {
        var body = new StringContent("{}", Encoding.UTF8, "application/json");
        var response = await _client.PostAsync("/api/webhooks/mercadopago", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithInvalidSignature_Returns403()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=12345");
        request.Content = new StringContent("{\"topic\":\"payment\"}", Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", "ts=1234567890,v1=invalidsignature");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithValidSignature_UnsupportedAction_Returns200()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.refunded\",\"data\":{\"id\":\"12345\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "12345");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=12345");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithValidSignature_WithoutDataId_Returns200()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"12345\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: null);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithValidSignatureAndNotification_Returns200AndPersistsWebhookEvent()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
        var (ts, signature) = ComputeSignature(body);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=54321");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var webhookEvents = await context.WebhookEvents.ToListAsync();

        var webhookEvent = Assert.Single(webhookEvents);
        Assert.Equal("MercadoPago", webhookEvent.Provider);
        Assert.Equal("54321", webhookEvent.ProviderReference);
        Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
    }

    [Fact]
    public async Task Webhook_WithDuplicateSignedNotification_StoresSingleWebhookEvent()
    {
        var dbName = $"WebhookDedupDb_{Guid.NewGuid()}";

        using var dedupFactory = new WebApplicationFactory<Program>()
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
                        ["PosSettings:MercadoPago:WebhookSecret"] = TestWebhookSecret,
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });
                builder.ConfigureServices(services =>
                {
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));

                    // EF InMemory does not enforce the unique (Provider, ProviderReference)
                    // index, so emulate the repository's insert-first dedup gate here.
                    services.AddSingleton<IWebhookEventRepository>(_ =>
                    {
                        var options = new DbContextOptionsBuilder<PosDbContext>()
                            .UseInMemoryDatabase(dbName)
                            .Options;
                        return new DedupingWebhookEventRepository(new PosDbContext(options));
                    });
                });
            });

        using var client = dedupFactory.CreateClient();

        using (var scope = dedupFactory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            await context.Database.EnsureCreatedAsync();
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
            var (ts, signature) = ComputeSignature(body);

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=54321");
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
            request.Headers.Add("x-request-id", "req-123");

            var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var scope = dedupFactory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var webhookEvents = await context.WebhookEvents.ToListAsync();

            var webhookEvent = Assert.Single(webhookEvents);
            Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
        }
    }

    [Fact]
    public async Task Webhook_ConcurrentSignedNotifications_AllRespondQuicklyWithinTimeoutBudget()
    {
        const int concurrentRequests = 10;

        var tasks = Enumerable.Range(0, concurrentRequests)
            .Select(async _ =>
            {
                var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
                var (ts, signature) = ComputeSignature(body);

                var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=54321");
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
                request.Headers.Add("x-request-id", "req-123");

                var stopwatch = Stopwatch.StartNew();
                var response = await _client.SendAsync(request);
                stopwatch.Stop();

                return (response, elapsed: stopwatch.Elapsed);
            })
            .ToArray();

        var results = await Task.WhenAll(tasks);

        foreach (var (response, elapsed) in results)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(
                elapsed < TimeSpan.FromSeconds(22),
                $"Webhook response took {elapsed.TotalMilliseconds:F0} ms, exceeding the 22 s timeout budget (expected sub-second; slowest was {results.Max(r => r.elapsed).TotalMilliseconds:F0} ms).");
        }
    }

    [Fact]
    public async Task Receive_WhenRepositoryThrows_PropagatesException()
    {
        var controller = new MercadoPagoWebhookController(
            new ThrowingWebhookEventRepository(),
            new PosSettings
            {
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    Enabled = true,
                    WebhookSecret = TestWebhookSecret
                }
            },
            NullLogger<MercadoPagoWebhookController>.Instance);

        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"99999\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "99999");

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        httpContext.Request.ContentType = "application/json";
        httpContext.Request.Headers["x-signature"] = $"ts={ts},v1={signature}";
        httpContext.Request.Headers["x-request-id"] = "req-123";
        httpContext.Request.QueryString = new QueryString("?data.id=99999");
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.Receive());
    }

    private (string ts, string signature) ComputeSignature(string rawBody, string? dataId = "54321")
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var requestId = "req-123";

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(dataId))
            parts.Add($"id:{dataId.ToLowerInvariant()}");
        parts.Add($"request-id:{requestId}");
        parts.Add($"ts:{ts}");

        var manifest = string.Join(';', parts) + ";";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestWebhookSecret));
        var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest)))
            .ToLowerInvariant();

        return (ts, signature);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Webhook Test Store", "321 Webhook Ave", null, null, null, null, null, null, "webhook-test", now);
        await context.Stores.AddAsync(store);

        await context.Products.AddAsync(new Product(ProductId, "WEBHOOKTEST001", "Webhook Test Product", null, UnitType.Unit, 0.10m, Guid.Empty, now, true));

        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 1, now));

        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 50m,
            UpdatedAt = now
        });

        var order = new EcommerceOrder(OrderId, StoreId, Guid.Empty, null, "Webhook Customer", "webhook@test.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 50m, 5m, 55m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items = [
                new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Webhook Test Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)
            ],
            PaymentTransactions = [
                new PaymentTransaction(Guid.NewGuid(), "MercadoPago", 55m, PaymentStatus.Pending, now, null, null, null)
            ]
        };
        await context.EcommerceOrders.AddAsync(order);

        await context.SaveChangesAsync();
    }

    private sealed class StubWebhookHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(200, new Dictionary<string, string>(), content));
        }
    }

    private sealed class DedupingWebhookEventRepository(PosDbContext context) : IWebhookEventRepository
    {
        private readonly HashSet<string> _storedReferences = new(StringComparer.Ordinal);

        public async Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
        {
            if (!_storedReferences.Add($"{webhookEvent.Provider}:{webhookEvent.ProviderReference}"))
            {
                return false;
            }

            await context.WebhookEvents.AddAsync(webhookEvent, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }

        public Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
            int batchSize,
            DateTime now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveAsync(CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(int take, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<WebhookEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class ThrowingWebhookEventRepository : IWebhookEventRepository
    {
        public Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Simulated database failure.");
        }

        public Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
            int batchSize,
            DateTime now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveAsync(CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(int take, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<WebhookEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }
}
