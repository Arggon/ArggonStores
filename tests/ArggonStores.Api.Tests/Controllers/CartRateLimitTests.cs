using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class CartRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<CartRateLimitTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CartRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private const string StoreSubdomain = "cart-ratelimit-store";

    public CartRateLimitTests(PostgreSqlDatabaseFixture<CartRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Cart:PermitLimit"] = "2",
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

    private static CreateOrUpdateCartRequest ValidRequest() => new()
    {
        Items =
        [
            new CartLineRequest { ProductId = ProductId, Quantity = 1m }
        ]
    };

    [Fact]
    public async Task UpsertCart_RateLimit_Returns429WithRetryAfter()
    {
        for (int i = 0; i < 3; i++)
        {
            var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", ValidRequest());

            if (i < 2)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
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
                Assert.True(body!.ContainsKey("retryAfter"), "429 response must include retryAfter field");
                Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
            }
        }
    }

    [Fact]
    public async Task UpsertCart_RateLimit_PartitionsByXForwardedFor()
    {
        for (int i = 0; i < 2; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
            request.Headers.Add("X-Forwarded-For", "203.0.113.10");
            request.Content = JsonContent.Create(ValidRequest());
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        var otherIpRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        otherIpRequest.Headers.Add("X-Forwarded-For", "203.0.113.11");
        otherIpRequest.Content = JsonContent.Create(ValidRequest());
        var otherIpResponse = await _client.SendAsync(otherIpRequest);
        Assert.Equal(HttpStatusCode.Created, otherIpResponse.StatusCode);

        var thirdRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        thirdRequest.Headers.Add("X-Forwarded-For", "203.0.113.10");
        thirdRequest.Content = JsonContent.Create(ValidRequest());
        var thirdResponse = await _client.SendAsync(thirdRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, thirdResponse.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_RateLimit_IgnoresSpoofedLeadingXForwardedForValues()
    {
        var spoofed = "203.0.113.99, 203.0.113.10";

        for (int i = 0; i < 2; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
            request.Headers.Add("X-Forwarded-For", spoofed);
            request.Content = JsonContent.Create(ValidRequest());
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        var otherTailRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        otherTailRequest.Headers.Add("X-Forwarded-For", "203.0.113.99, 203.0.113.11");
        otherTailRequest.Content = JsonContent.Create(ValidRequest());
        var otherTailResponse = await _client.SendAsync(otherTailRequest);
        Assert.Equal(HttpStatusCode.Created, otherTailResponse.StatusCode);

        var thirdRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        thirdRequest.Headers.Add("X-Forwarded-For", spoofed);
        thirdRequest.Content = JsonContent.Create(ValidRequest());
        var thirdResponse = await _client.SendAsync(thirdRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, thirdResponse.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_RateLimit_FallsBackToRemoteIpWhenHeaderInvalid()
    {
        for (int i = 0; i < 3; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
            request.Headers.Add("X-Forwarded-For", "not-an-ip");
            request.Content = JsonContent.Create(ValidRequest());
            var response = await _client.SendAsync(request);
            if (i < 2)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task UpsertCart_RateLimit_FallsBackToRemoteIpOnTrailingComma()
    {
        for (int i = 0; i < 3; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
            request.Headers.Add("X-Forwarded-For", "203.0.113.10,");
            request.Content = JsonContent.Create(ValidRequest());
            var response = await _client.SendAsync(request);
            if (i < 2)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task UpsertCart_RateLimit_KeysOnLastValueAcrossMultiLineHeader()
    {
        for (int i = 0; i < 2; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
            request.Headers.Add("X-Forwarded-For", new[] { "203.0.113.99", "203.0.113.10" });
            request.Content = JsonContent.Create(ValidRequest());
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        var otherTail = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        otherTail.Headers.Add("X-Forwarded-For", new[] { "203.0.113.99", "203.0.113.11" });
        otherTail.Content = JsonContent.Create(ValidRequest());
        var otherTailResponse = await _client.SendAsync(otherTail);
        Assert.Equal(HttpStatusCode.Created, otherTailResponse.StatusCode);

        var third = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        third.Headers.Add("X-Forwarded-For", new[] { "203.0.113.99", "203.0.113.10" });
        third.Content = JsonContent.Create(ValidRequest());
        var thirdResponse = await _client.SendAsync(third);
        Assert.Equal(HttpStatusCode.TooManyRequests, thirdResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteCart_RateLimit_NormalDeletePasses_ThenReturns429WithRetryAfter()
    {
        // POST spends 1 of the 2-request CartPolicy budget; the first DELETE
        // (task-issue-30) spends the second and must still pass normally.
        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", ValidRequest());
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var cart = await createResponse.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
        Assert.NotNull(cart);
        var cartId = cart!["id"].GetString();
        Assert.False(string.IsNullOrEmpty(cartId));

        var deleteResponse = await _client.DeleteAsync($"/api/storefront/carts/{cartId}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        // Third request against the same per-IP partition hits the fixed window.
        var throttledResponse = await _client.DeleteAsync($"/api/storefront/carts/{Guid.NewGuid()}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.TooManyRequests, throttledResponse.StatusCode);
        Assert.True(throttledResponse.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

        var retryAfterValue = throttledResponse.Headers.GetValues("Retry-After").First();
        Assert.True(int.TryParse(retryAfterValue, out var retryAfterSeconds),
            $"Retry-After must be a positive integer, got '{retryAfterValue}'");
        Assert.InRange(retryAfterSeconds, 1, 60);

        var body = await throttledResponse.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
        Assert.NotNull(body);
        Assert.True(body!.ContainsKey("retryAfter"), "429 response must include retryAfter field");
        Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
    }

    [Fact]
    public async Task DeleteCart_RateLimit_PartitionsByXForwardedFor()
    {
        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", ValidRequest());
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var cart = await createResponse.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
        Assert.NotNull(cart);
        var cartId = Guid.Parse(cart!["id"].GetString()!);

        // Two DELETEs from 203.0.113.20 exhaust the CartPolicy budget (the POST
        // came from the test client's default IP, so the partition is separate).
        // DELETE is idempotent: the second one is a 404 but still spends budget.
        var firstRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/storefront/carts/{cartId}?subdomain={StoreSubdomain}");
        firstRequest.Headers.Add("X-Forwarded-For", "203.0.113.20");
        var firstResponse = await _client.SendAsync(firstRequest);
        Assert.Equal(HttpStatusCode.NoContent, firstResponse.StatusCode);

        var secondRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/storefront/carts/{cartId}?subdomain={StoreSubdomain}");
        secondRequest.Headers.Add("X-Forwarded-For", "203.0.113.20");
        var secondResponse = await _client.SendAsync(secondRequest);
        Assert.Equal(HttpStatusCode.NotFound, secondResponse.StatusCode);

        var throttledRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/storefront/carts/{cartId}?subdomain={StoreSubdomain}");
        throttledRequest.Headers.Add("X-Forwarded-For", "203.0.113.20");
        var throttledResponse = await _client.SendAsync(throttledRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttledResponse.StatusCode);

        // A different IP keeps its own budget and gets a normal (idempotent 404) response.
        var otherIpRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/storefront/carts/{cartId}?subdomain={StoreSubdomain}");
        otherIpRequest.Headers.Add("X-Forwarded-For", "203.0.113.21");
        var otherIpResponse = await _client.SendAsync(otherIpRequest);
        Assert.Equal(HttpStatusCode.NotFound, otherIpResponse.StatusCode);
    }

    private async Task SeedTestDataAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Cart Rate Limit Store", "123 Storefront Ave", StoreSubdomain)
            .WithCategory(DairyCategoryId, "Dairy")
            .WithProduct(ProductId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, DairyCategoryId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 100m, 0)
            .WithPrice(StoreId, ProductId, 3.99m);

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
