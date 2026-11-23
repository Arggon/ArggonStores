using System.Net;
using System.Net.Http.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;






public class SetConnectionRemoteIpAddressFilter(string remoteIpAddress) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            var ip = IPAddress.Parse(remoteIpAddress);
            app.Use(async (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = ip;
                await nextMiddleware();
            });
            next(app);
        };
}













public class ForwardedHeadersRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<ForwardedHeadersRateLimitTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<ForwardedHeadersRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _trustedProxyFactory;
    private readonly WebApplicationFactory<Program> _untrustedProxyFactory;
    private HttpClient _trustedProxyClient = null!;
    private HttpClient _untrustedProxyClient = null!;

    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private const string StoreSubdomain = "forwardedheaders-ratelimit-store";

    private const int PermitLimit = 2;

    public ForwardedHeadersRateLimitTests(PostgreSqlDatabaseFixture<ForwardedHeadersRateLimitTests> fixture)
    {
        _fixture = fixture;




        _trustedProxyFactory = CreateFactory(knownProxies: "127.0.0.1", connectionIp: "127.0.0.1");




        _untrustedProxyFactory = CreateFactory(knownProxies: "192.0.2.1", connectionIp: "198.51.100.7");
    }

    private WebApplicationFactory<Program> CreateFactory(string knownProxies, string connectionIp)
    {
        return new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ForwardedHeaders:KnownProxies:0"] = knownProxies,





                        ["ForwardedHeaders:KnownProxies:1"] = "0.0.0.0",
                        ["RateLimiting:Cart:PermitLimit"] = PermitLimit.ToString(),
                        ["RateLimiting:Cart:WindowMinutes"] = "1",
                        ["RateLimiting:Order:PermitLimit"] = "1000",
                        ["RateLimiting:Order:WindowSeconds"] = "60"
                    });
                });







                builder.ConfigureServices(services =>
                    services.AddSingleton<IStartupFilter>(new SetConnectionRemoteIpAddressFilter(connectionIp)));
            });
    }

    public async Task InitializeAsync()
    {
        _trustedProxyClient = _trustedProxyFactory.CreateClient();
        _untrustedProxyClient = _untrustedProxyFactory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();
    }

    public async Task DisposeAsync()
    {
        _trustedProxyClient.Dispose();
        _untrustedProxyClient.Dispose();
        await _trustedProxyFactory.DisposeAsync();
        await _untrustedProxyFactory.DisposeAsync();
    }

    private static CreateOrUpdateCartRequest ValidRequest() => new()
    {
        Items =
        [
            new CartLineRequest { ProductId = ProductId, Quantity = 1m }
        ]
    };

    private static HttpRequestMessage CartRequest(HttpClient client, string? forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}");
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }
        request.Content = JsonContent.Create(ValidRequest());
        return request;
    }

    [Fact]
    public async Task SpoofedForwardedFor_FromUntrustedSource_DoesNotCreateFreshPartition()
    {




        for (var i = 0; i <= PermitLimit; i++)
        {
            var response = await _untrustedProxyClient.SendAsync(
                CartRequest(_untrustedProxyClient, $"203.0.113.{50 + i}"));

            if (i < PermitLimit)
            {
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
            else
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
                Assert.True(response.Headers.Contains("Retry-After"));
            }
        }


        var stillLimited = await _untrustedProxyClient.SendAsync(
            CartRequest(_untrustedProxyClient, "203.0.113.200"));
        Assert.Equal(HttpStatusCode.TooManyRequests, stillLimited.StatusCode);
    }

    [Fact]
    public async Task ForwardedFor_FromTrustedProxy_PartitionsByForwardedIp()
    {

        for (var i = 0; i < PermitLimit; i++)
        {
            var response = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, "203.0.113.60"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }


        var otherIp = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, "203.0.113.61"));
        Assert.Equal(HttpStatusCode.Created, otherIp.StatusCode);


        var sameIp = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, "203.0.113.60"));
        Assert.Equal(HttpStatusCode.TooManyRequests, sameIp.StatusCode);


        var noHeader = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, null));
        Assert.Equal(HttpStatusCode.Created, noHeader.StatusCode);
    }

    private async Task SeedTestDataAsync()
    {
        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Forwarded Headers Rate Limit Store", "124 Storefront Ave", StoreSubdomain)
            .WithCategory(DairyCategoryId, "Dairy")
            .WithProduct(ProductId, "7891234567891", "Butter 200g", UnitType.Unit, 0.10m, DairyCategoryId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 1000m, 0)
            .WithPrice(StoreId, ProductId, 4.99m);

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
