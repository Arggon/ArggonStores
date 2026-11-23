using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;






public class StoreCrudServiceTests
{
    private static QueryCacheService NewCache() =>
        new(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);

    private static StoreCrudService BuildService(Mock<IApiClient> api, QueryCacheService cache) =>
        new(api.Object, new StoreCacheService(
            cache,
            new Mock<IStockVersionService>().Object,
            new Mock<IBroadcastChannelService>().Object));

    [Fact]
    public void Service_DoesNotExposeStoreList()
    {
        Assert.Null(typeof(IStoreCrudService).GetMethod("GetStoresAsync"));
    }

    [Fact]
    public async Task UpdateStoreAsync_InvalidatesCachedStoreDetail()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        var storeId = Guid.NewGuid();
        api.Setup(a => a.GetAsync<StoreDto>($"/api/stores/{storeId}", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreDto { Id = storeId, Name = "Centro", Subdomain = "centro" });
        api.Setup(a => a.PutAsync<StoreDto>($"/api/stores/{storeId}", It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreDto { Id = storeId, Name = "Renamed", Subdomain = "centro" });

        var service = BuildService(api, cache);

        _ = await service.GetStoreAsync(storeId);
        Assert.True(cache.IsCached(QueryKeys.Store(storeId)));

        await service.UpdateStoreAsync(storeId, new UpdateStoreDto { Name = "Renamed" });

        Assert.False(cache.IsCached(QueryKeys.Store(storeId)));
    }
}
