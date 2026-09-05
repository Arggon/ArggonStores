using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Tests.Services;

public class QueryCacheIsolationTests
{
    private static (QueryCacheService Cache, Mock<IApiClient> Api, Mock<IAuthState> Auth, Mock<IStockVersionService> Version) CreateHarness()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns((string?)null);
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("1");
        return (cache, api, auth, version);
    }

    private static PaginatedResponse<ProductDto> PageWith(string name) => new()
    {
        Items = new List<ProductDto> { new() { Name = name } },
        TotalCount = 1,
        Page = 1,
        PageSize = 20
    };

    [Fact]
    public void ClearAll_RemovesEveryCachedEntry()
    {
        var harness = CreateHarness();

        _ = harness.Cache.GetOrFetchAsync("one", () => Task.FromResult(1));
        _ = harness.Cache.GetOrFetchAsync("two", () => Task.FromResult(2));

        Assert.True(harness.Cache.IsCached("one"));
        Assert.True(harness.Cache.IsCached("two"));

        harness.Cache.ClearAll();

        Assert.False(harness.Cache.IsCached("one"));
        Assert.False(harness.Cache.IsCached("two"));
    }

    [Fact]
    public async Task GetProductsAsync_CacheKeyIsStoreScoped_NoCrossStoreLeak()
    {
        var (cache, api, auth, version) = CreateHarness();
        var service = new ProductService(api.Object, cache, version.Object, auth.Object, new Mock<IBroadcastChannelService>().Object);
        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();

        api.SetupSequence(a => a.GetAsync<PaginatedResponse<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PageWith("Store A Product"))
            .ReturnsAsync(PageWith("Store B Product"));

        auth.SetupGet(a => a.StoreId).Returns(storeA.ToString());
        var first = await service.GetProductsAsync();
        Assert.Equal("Store A Product", first.Data!.Items[0].Name);

        auth.SetupGet(a => a.StoreId).Returns(storeB.ToString());
        var second = await service.GetProductsAsync();
        Assert.Equal("Store B Product", second.Data!.Items[0].Name);
    }

    [Fact]
    public async Task GetProductsAsync_SameStore_UsesCachedValue()
    {
        var (cache, api, auth, version) = CreateHarness();
        var service = new ProductService(api.Object, cache, version.Object, auth.Object, new Mock<IBroadcastChannelService>().Object);
        var store = Guid.NewGuid();

        api.SetupSequence(a => a.GetAsync<PaginatedResponse<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PageWith("First Fetch"))
            .ReturnsAsync(PageWith("Second Fetch"));

        auth.SetupGet(a => a.StoreId).Returns(store.ToString());
        var first = await service.GetProductsAsync();
        var second = await service.GetProductsAsync();

        Assert.Equal("First Fetch", first.Data!.Items[0].Name);
        Assert.Equal("First Fetch", second.Data!.Items[0].Name);
    }

    [Fact]
    public async Task DashboardService_CacheKeyIsStoreScoped_NoCrossStoreLeak()
    {
        var (cache, api, auth, version) = CreateHarness();
        var service = new DashboardService(api.Object, cache, version.Object, auth.Object);
        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();

        api.SetupSequence(a => a.GetAsync<DashboardStatsResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DashboardStatsResponse { TotalSkuCount = 5 })
            .ReturnsAsync(new DashboardStatsResponse { TotalSkuCount = 0 });

        auth.SetupGet(a => a.StoreId).Returns(storeA.ToString());
        var first = await service.GetStatsAsync();
        Assert.Equal(5, first.Data!.TotalSkuCount);

        auth.SetupGet(a => a.StoreId).Returns(storeB.ToString());
        var second = await service.GetStatsAsync();
        Assert.Equal(0, second.Data!.TotalSkuCount);
    }
}
