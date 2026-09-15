using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the shared anonymous public read policy
/// (spec storefront-public-read-hardening): one generous sliding-window
/// budget per client IP across the storefront/public/marketplace reads,
/// independent of the write policies.
/// </summary>
public class PublicReadRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<PublicReadRateLimitTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PublicReadRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private const string StoreSubdomain = "publicread-ratelimit-store";

    // Matches CartRateLimitTests: the permit limit is overridden to 2 so the
    // third request from the same partition exceeds the threshold.
    private const int PermitLimit = 2;

    public PublicReadRateLimitTests(PostgreSqlDatabaseFixture<PublicReadRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:PublicRead:PermitLimit"] = PermitLimit.ToString(),
                        ["RateLimiting:PublicRead:WindowSeconds"] = "60",
                        // Cart creation upserts its own budget; raise it so only
                        // PublicReadPolicy is under test.
                        ["RateLimiting:Cart:PermitLimit"] = "1000",
                        ["RateLimiting:Cart:WindowMinutes"] = "1"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<HttpResponseMessage> GetProductsAsync(string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/storefront/products?subdomain={StoreSubdomain}");
        request.Headers.Add("X-Forwarded-For", clientIp);
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> CreateCartAsync(string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        request.Headers.Add("X-Forwarded-For", clientIp);
        request.Content = JsonContent.Create(new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductId, Quantity = 1m }
            ]
        });
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task GetProducts_RateLimit_Returns429WithRetryAfter()
    {
        for (int i = 0; i <= PermitLimit; i++)
        {
            var response = await GetProductsAsync("203.0.113.10");

            if (i < PermitLimit)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
                Assert.True(response.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

                var retryAfterValue = response.Headers.GetValues("Retry-After").First();
                Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
                    $"Retry-After must be a positive integer, got '{retryAfterValue}'");
                Assert.InRange(retryAfterSeconds, 1, 60);

                var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
                Assert.NotNull(body);
                Assert.True(body!.ContainsKey("error"), "429 response must include error field");
                Assert.True(body.ContainsKey("retryAfter"), "429 response must include retryAfter field");
                Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
            }
        }
    }

    [Fact]
    public async Task GetProducts_RateLimit_PartitionsByClientIp()
    {
        // Exhaust the limit for one client IP.
        for (int i = 0; i < PermitLimit; i++)
        {
            var response = await GetProductsAsync("203.0.113.20");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // A different client IP gets its own partition.
        var otherIpResponse = await GetProductsAsync("203.0.113.21");
        Assert.Equal(HttpStatusCode.OK, otherIpResponse.StatusCode);

        // The exhausted partition is still limited.
        var sameIpResponse = await GetProductsAsync("203.0.113.20");
        Assert.Equal(HttpStatusCode.TooManyRequests, sameIpResponse.StatusCode);
    }

    [Fact]
    public async Task GetProducts_RateLimit_DoesNotConsumeWritePolicyBudget()
    {
        // Exhaust the public read partition for one client IP.
        for (int i = 0; i <= PermitLimit; i++)
        {
            var response = await GetProductsAsync("203.0.113.30");
            if (i < PermitLimit)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            }
        }

        // Cart creation keeps its own budget: the write succeeds from the
        // same exhausted IP.
        var cartResponse = await CreateCartAsync("203.0.113.30");
        Assert.Equal(HttpStatusCode.Created, cartResponse.StatusCode);
    }

    [Fact]
    public async Task GetPublicStore_RateLimit_Returns429()
    {
        // PublicController is covered at controller level by the same
        // PublicReadPolicy (spec scenario: public store detail is rate limited).
        for (int i = 0; i <= PermitLimit; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"/api/public/stores/{StoreSubdomain}");
            request.Headers.Add("X-Forwarded-For", "203.0.113.40");

            var response = await _client.SendAsync(request);

            if (i < PermitLimit)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            }
        }
    }

    private async Task SeedTestDataAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Public Read Rate Limit Store", "123 Storefront Ave", StoreSubdomain)
            .WithCategory(DairyCategoryId, "Dairy")
            .WithProduct(ProductId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, DairyCategoryId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 100m, 0)
            .WithPrice(StoreId, ProductId, 3.99m);

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
