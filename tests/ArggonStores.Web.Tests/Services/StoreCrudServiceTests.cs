using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Pins the StoreCrudService stores-list contract to the API shape: GET /api/stores
/// returns List&lt;StoreSummaryDto&gt; (StoresController.GetAll projects summaries), so the
/// client service must deserialize and expose summaries — not full StoreDto records.
/// Regression cover for task-fix-storecrudservice-type-mismatch-on-stores-list.
/// </summary>
public class StoreCrudServiceTests
{
    private static QueryCacheService NewCache() =>
        new(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);

    private static StoreCrudService BuildService(Mock<IApiClient> api, QueryCacheService cache) =>
        new(api.Object, new StoreCacheService(
            cache,
            new Mock<IStockVersionService>().Object,
            new Mock<IBroadcastChannelService>().Object));

    private static List<StoreSummaryDto> SummaryPayload() =>
    [
        new() { Id = Guid.NewGuid(), Name = "Centro", LogoUrl = null, FooterMessage = "Gracias por su compra", Address = "Av. Siempre Viva 742", Subdomain = "centro", IsActive = true },
        new() { Id = Guid.NewGuid(), Name = "Norte", LogoUrl = "/img/n.png", FooterMessage = null, Address = null, Subdomain = "norte", IsActive = false },
    ];

    [Fact]
    public async Task GetStoresAsync_RequestsStoresEndpoint_AndExposesSummaries()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        api.Setup(a => a.GetAsync<List<StoreSummaryDto>>("/api/stores", It.IsAny<CancellationToken>()))
            .ReturnsAsync(SummaryPayload());

        var service = BuildService(api, cache);

        var result = await service.GetStoresAsync();

        Assert.False(result.IsError);
        Assert.NotNull(result.Data);
        var centro = Assert.Single(result.Data!, s => s.Subdomain == "centro");
        Assert.Equal("Centro", centro.Name);
        Assert.Equal("Gracias por su compra", centro.FooterMessage);
        Assert.True(centro.IsActive);
        // Typed contract with the API projection: the list is summaries, not StoreDto.
        Assert.IsType<StoreSummaryDto>(result.Data![0]);
        api.Verify(a => a.GetAsync<List<StoreSummaryDto>>("/api/stores", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStoresAsync_CachesSummaryListUnderStoresKey()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        api.Setup(a => a.GetAsync<List<StoreSummaryDto>>("/api/stores", It.IsAny<CancellationToken>()))
            .ReturnsAsync(SummaryPayload());

        var service = BuildService(api, cache);

        var first = await service.GetStoresAsync();
        var second = await service.GetStoresAsync();

        Assert.Same(first.Data, second.Data);
        Assert.False(second.IsStale);
        api.Verify(a => a.GetAsync<List<StoreSummaryDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateStoreAsync_InvalidatesCachedSummaryList()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        api.Setup(a => a.GetAsync<List<StoreSummaryDto>>("/api/stores", It.IsAny<CancellationToken>()))
            .ReturnsAsync(SummaryPayload());
        var storeId = Guid.NewGuid();
        api.Setup(a => a.PutAsync<StoreDto>($"/api/stores/{storeId}", It.IsAny<UpdateStoreDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreDto { Id = storeId, Name = "Renamed", Subdomain = "centro" });

        var service = BuildService(api, cache);

        _ = await service.GetStoresAsync();
        Assert.True(cache.IsCached(QueryKeys.Stores()));

        await service.UpdateStoreAsync(storeId, new UpdateStoreDto { Name = "Renamed" });

        Assert.False(cache.IsCached(QueryKeys.Stores()));
        Assert.False(cache.IsCached(QueryKeys.Store(storeId)));
    }
}
