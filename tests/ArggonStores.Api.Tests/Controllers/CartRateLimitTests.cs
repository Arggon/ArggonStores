using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class CartRateLimitTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private const string StoreSubdomain = "cart-ratelimit-store";

    public CartRateLimitTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresTest_SuperSecret_Key_For_JWT_2026_256bit_Min",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["RateLimiting:Cart:PermitLimit"] = "2",
                        ["RateLimiting:Cart:WindowMinutes"] = "1",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"CartRateLimitTestDb_{Guid.NewGuid()}";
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

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var dairy = new Category { Id = DairyCategoryId, Name = "Dairy" };
        await context.Categories.AddAsync(dairy);

        await context.Stores.AddAsync(new Store(StoreId, "Cart Rate Limit Store", "123 Storefront Ave", null, null, null, null, null, null, StoreSubdomain, now));

        await context.Products.AddAsync(new Product(ProductId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, DairyCategoryId, now, true));

        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            AddedAt = now,
            IsActive = true
        });

        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 0, now));

        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 3.99m,
            UpdatedAt = now
        });

        await context.SaveChangesAsync();
    }
}
