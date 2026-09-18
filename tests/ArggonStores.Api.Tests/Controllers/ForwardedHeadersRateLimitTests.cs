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

/// <summary>
/// Test-only startup filter that stamps a fixed IP on
/// <see cref="HttpContext.Connection.RemoteIpAddress"/> before any other
/// middleware runs (startup filters wrap the Program.cs pipeline).
/// </summary>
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

/// <summary>
/// Verifies that the rate-limit client partition is driven by Forwarded Headers
/// Middleware instead of raw <c>X-Forwarded-For</c> parsing:
/// <list type="bullet">
/// <item>From an UNTRUSTED source (loopback is NOT a known proxy), a spoofed
/// <c>X-Forwarded-For</c> does NOT create a fresh partition — the 429 is still
/// reached on the same request count.</item>
/// <item>From a TRUSTED proxy (loopback registered in
/// <c>ForwardedHeaders:KnownProxies</c>, mirroring appsettings.Testing.json),
/// the forwarded IP partitions the limiter.</item>
/// </list>
/// </summary>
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

        // Trusted-proxy scenario: the connection arrives from loopback, which
        // is registered as a KnownProxy, so the middleware honors
        // X-Forwarded-For.
        _trustedProxyFactory = CreateFactory(knownProxies: "127.0.0.1", connectionIp: "127.0.0.1");

        // Untrusted scenario: only an unreachable address is trusted, and the
        // connection arrives from a public TEST-NET-2 address that is NOT a
        // known proxy — any X-Forwarded-For it sends must be ignored.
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
                        // 0.0.0.0 never matches a real peer address; this
                        // entry displaces the "::1" that appsettings.Testing.json
                        // registers for the trusted-proxy scenario (config
                        // arrays merge by index), so no unintended address is
                        // trusted.
                        ["ForwardedHeaders:KnownProxies:1"] = "0.0.0.0",
                        ["RateLimiting:Cart:PermitLimit"] = PermitLimit.ToString(),
                        ["RateLimiting:Cart:WindowMinutes"] = "1",
                        ["RateLimiting:Order:PermitLimit"] = "1000",
                        ["RateLimiting:Order:WindowSeconds"] = "60"
                    });
                });
                // Middleware registered by IStartupFilter runs OUTSIDE (before)
                // the pipeline declared in Program.cs, so the connection IP is
                // already set when ForwardedHeadersMiddleware evaluates whether
                // the request came from a trusted proxy. The TestServer leaves
                // Connection.RemoteIpAddress null by default, which the
                // middleware treats as trusted, so without this filter the
                // "untrusted source" scenario could not be simulated.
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
        // Each request claims a DIFFERENT client IP via X-Forwarded-For, which
        // under the old manual parsing would create a fresh partition per IP.
        // Loopback is not a trusted proxy in this factory, so the header must
        // be ignored and the limit must trip on the same request count.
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

        // Even more spoofed IPs stay limited — no fresh partition was created.
        var stillLimited = await _untrustedProxyClient.SendAsync(
            CartRequest(_untrustedProxyClient, "203.0.113.200"));
        Assert.Equal(HttpStatusCode.TooManyRequests, stillLimited.StatusCode);
    }

    [Fact]
    public async Task ForwardedFor_FromTrustedProxy_PartitionsByForwardedIp()
    {
        // Exhaust the partition for one forwarded client IP.
        for (var i = 0; i < PermitLimit; i++)
        {
            var response = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, "203.0.113.60"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // A different forwarded IP gets its own fresh partition.
        var otherIp = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, "203.0.113.61"));
        Assert.Equal(HttpStatusCode.Created, otherIp.StatusCode);

        // The exhausted forwarded-IP partition is still limited.
        var sameIp = await _trustedProxyClient.SendAsync(CartRequest(_trustedProxyClient, "203.0.113.60"));
        Assert.Equal(HttpStatusCode.TooManyRequests, sameIp.StatusCode);

        // Requests without the header fall back to the direct connection IP.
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
