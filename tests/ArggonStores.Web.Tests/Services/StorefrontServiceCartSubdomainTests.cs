using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// task-storefront-getcartasync-sin-subdominio: GetCartById on the API declares
/// [FromQuery] string subdomain and ResolveRequiredStoreAsync 400s without one, so
/// GetCartAsync must thread the subdomain like every other storefront cart call.
/// The cache key must be scoped per subdomain too, and DeleteCartAsync must
/// invalidate the same scoped key.
/// </summary>
public class StorefrontServiceCartSubdomainTests
{
    private static (StorefrontService Service, Mock<IApiClient> Api, IMemoryCache Cache) Create()
    {
        var api = new Mock<IApiClient>();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var queryCache = new QueryCacheService(cache, NullLogger<QueryCacheService>.Instance);
        return (new StorefrontService(api.Object, queryCache), api, cache);
    }

    private static PublicCartDto CartResult(Guid cartId) => new() { Id = cartId, Total = 10m };

    [Fact]
    public async Task GetCartAsync_WithSubdomain_SendsSubdomainQueryParameter()
    {
        var (service, api, _) = Create();
        var cartId = Guid.NewGuid();
        api.Setup(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult(cartId));

        await service.GetCartAsync(cartId, "tienda");

        api.Verify(a => a.PublicGetAsync<PublicCartDto>(
            $"/api/storefront/carts/{cartId}?subdomain=tienda", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetCartAsync_WithoutSubdomain_SendsNoQueryParameter()
    {
        var (service, api, _) = Create();
        var cartId = Guid.NewGuid();
        api.Setup(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult(cartId));

        await service.GetCartAsync(cartId);

        api.Verify(a => a.PublicGetAsync<PublicCartDto>(
            $"/api/storefront/carts/{cartId}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetCartAsync_DifferentSubdomains_DoNotShareCacheEntry()
    {
        var (service, api, _) = Create();
        var cartId = Guid.NewGuid();
        api.Setup(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult(cartId));

        var first = await service.GetCartAsync(cartId, "tienda");
        // Second call for a different store must reach the API again, not be served
        // from the first store's cached entry (30s stale time would otherwise serve it).
        var second = await service.GetCartAsync(cartId, "otra");

        Assert.Equal(cartId, first.Data?.Id);
        Assert.Equal(cartId, second.Data?.Id);
        api.Verify(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task GetCartAsync_SameSubdomain_ServedFromCacheWithinStaleTime()
    {
        var (service, api, _) = Create();
        var cartId = Guid.NewGuid();
        api.Setup(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult(cartId));

        await service.GetCartAsync(cartId, "tienda");
        await service.GetCartAsync(cartId, "tienda");

        api.Verify(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteCartAsync_WithSubdomain_InvalidatesScopedCacheEntry()
    {
        var (service, api, _) = Create();
        var cartId = Guid.NewGuid();
        api.Setup(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult(cartId));
        api.Setup(a => a.PublicDeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await service.GetCartAsync(cartId, "tienda");
        await service.DeleteCartAsync(cartId, "tienda");
        await service.GetCartAsync(cartId, "tienda");

        api.Verify(a => a.PublicGetAsync<PublicCartDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void QueryKeysCart_NullOrEmptySubdomain_KeepsLegacyKeyShape(string? subdomain)
    {
        var cartId = Guid.NewGuid();
        Assert.Equal($"cart:{cartId}", QueryKeys.Cart(cartId, subdomain));
        Assert.Equal(QueryKeys.Cart(cartId), QueryKeys.Cart(cartId, subdomain));
    }

    [Fact]
    public void QueryKeysCart_SubdomainIsEscapedAndScoped()
    {
        var cartId = Guid.NewGuid();
        var plain = QueryKeys.Cart(cartId, "tienda");
        var colon = QueryKeys.Cart(cartId, "a:b");

        Assert.Equal($"cart:tienda:{cartId}", plain);
        Assert.NotEqual(plain, colon);
        Assert.DoesNotContain("a:b", colon);
        Assert.Equal(QueryKeys.Cart(cartId, "a:b"), colon);
    }
}
