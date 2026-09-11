using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class OrderRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<OrderRateLimitTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<OrderRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private const string StoreSubdomain = "order-ratelimit-store";

    // Matches CartRateLimitTests: the permit limit is overridden to 2 so the
    // third request from the same partition exceeds the threshold.
    private const int PermitLimit = 2;

    public OrderRateLimitTests(PostgreSqlDatabaseFixture<OrderRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Order:PermitLimit"] = PermitLimit.ToString(),
                        ["RateLimiting:Order:WindowSeconds"] = "60",
                        // Order creation upserts a cart first; keep the cart policy
                        // out of the way so only OrderPolicy is under test.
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

    private static CreateOrUpdateCartRequest CartRequest() => new()
    {
        Items =
        [
            new CartLineRequest { ProductId = ProductId, Quantity = 1m }
        ]
    };

    /// <summary>
    /// Upserts a cart via the API and returns its id. Cart upserts count against
    /// CartPolicy, which is why the test factory raises the cart limit.
    /// </summary>
    private async Task<Guid> CreateCartAsync(string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        request.Headers.Add("X-Forwarded-For", clientIp);
        request.Content = JsonContent.Create(CartRequest());
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var cart = await response.Content.ReadFromJsonAsync<JsonElement>();
        return cart.GetProperty("id").GetGuid();
    }

    private async Task<HttpResponseMessage> CreateOrderAsync(Guid cartId, string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders?subdomain={StoreSubdomain}");
        request.Headers.Add("X-Forwarded-For", clientIp);
        request.Content = JsonContent.Create(new CreateOrderRequest
        {
            CartId = cartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup"
        });
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task CreateOrder_RateLimit_Returns429WithRetryAfter()
    {
        for (int i = 0; i <= PermitLimit; i++)
        {
            var cartId = await CreateCartAsync("203.0.113.20");
            var response = await CreateOrderAsync(cartId, "203.0.113.20");

            if (i < PermitLimit)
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
                Assert.True(body!.ContainsKey("error"), "429 response must include error field");
                Assert.True(body.ContainsKey("retryAfter"), "429 response must include retryAfter field");
                Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");
            }
        }
    }

    [Fact]
    public async Task CreateOrder_UnderThreshold_NotLimited()
    {
        for (int i = 0; i < PermitLimit; i++)
        {
            var cartId = await CreateCartAsync("203.0.113.40");
            var response = await CreateOrderAsync(cartId, "203.0.113.40");
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    [Fact]
    public async Task CreateOrder_RateLimit_PartitionsByClientIp()
    {
        // Exhaust the limit for one client IP.
        for (int i = 0; i < PermitLimit; i++)
        {
            var cartId = await CreateCartAsync("203.0.113.30");
            var response = await CreateOrderAsync(cartId, "203.0.113.30");
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // A different client IP gets its own partition.
        var otherCartId = await CreateCartAsync("203.0.113.31");
        var otherIpResponse = await CreateOrderAsync(otherCartId, "203.0.113.31");
        Assert.Equal(HttpStatusCode.Created, otherIpResponse.StatusCode);

        // The exhausted partition is still limited.
        var sameIpCartId = await CreateCartAsync("203.0.113.30");
        var sameIpResponse = await CreateOrderAsync(sameIpCartId, "203.0.113.30");
        Assert.Equal(HttpStatusCode.TooManyRequests, sameIpResponse.StatusCode);
    }

    private async Task SeedTestDataAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Order Rate Limit Store", "123 Storefront Ave", StoreSubdomain)
            .WithCategory(DairyCategoryId, "Dairy")
            .WithProduct(ProductId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, DairyCategoryId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 1000m, 0)
            .WithPrice(StoreId, ProductId, 3.99m);

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
