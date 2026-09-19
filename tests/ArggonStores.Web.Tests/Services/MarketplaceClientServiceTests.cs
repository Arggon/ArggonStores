using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Pins the MarketplaceClientService public-stores contracts to the API shapes:
/// GET /api/public/stores returns List&lt;StoreSummaryDto&gt; (PublicController.GetAll projects
/// summaries) while GET /api/public/stores/{subdomain} returns the full PublicStoreDto
/// (PublicController.GetBySubdomain maps through PublicStoreMapper). The list must
/// deserialize summaries — not PublicStoreDto records — so phantom fields
/// (Phone/Email/Hours/CurrencySymbol/…) can never pretend to be populated.
/// Regression cover for task-audit-typing-of-public-stores-consumers.
/// </summary>
public class MarketplaceClientServiceTests
{
    private static QueryCacheService NewCache() =>
        new(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);

    private static MarketplaceClientService BuildService(Mock<IApiClient> api, QueryCacheService cache) =>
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
    public async Task GetPublicStoresAsync_RequestsPublicStoresEndpoint_AndExposesSummaries()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PublicGetAsync<List<StoreSummaryDto>>("/api/public/stores", It.IsAny<CancellationToken>()))
            .ReturnsAsync(SummaryPayload());

        var service = BuildService(api, cache);

        var result = await service.GetPublicStoresAsync();

        Assert.False(result.IsError);
        Assert.NotNull(result.Data);
        var centro = Assert.Single(result.Data!, s => s.Subdomain == "centro");
        Assert.Equal("Centro", centro.Name);
        Assert.Equal("Gracias por su compra", centro.FooterMessage);
        Assert.True(centro.IsActive);
        // Typed contract with the API projection: the list is summaries, not PublicStoreDto.
        Assert.IsType<StoreSummaryDto>(result.Data![0]);
        api.Verify(a => a.PublicGetAsync<List<StoreSummaryDto>>("/api/public/stores", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPublicStoresAsync_CachesSummaryListUnderPublicStoresKey()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PublicGetAsync<List<StoreSummaryDto>>("/api/public/stores", It.IsAny<CancellationToken>()))
            .ReturnsAsync(SummaryPayload());

        var service = BuildService(api, cache);

        var first = await service.GetPublicStoresAsync();
        var second = await service.GetPublicStoresAsync();

        Assert.Same(first.Data, second.Data);
        Assert.False(second.IsStale);
        Assert.True(cache.IsCached(QueryKeys.PublicStores()));
        api.Verify(a => a.PublicGetAsync<List<StoreSummaryDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPublicStoreAsync_KeepsFullPublicStoreDtoForBySubdomainEndpoint()
    {
        var cache = NewCache();
        var api = new Mock<IApiClient>();
        var subdomain = "centro";
        api.Setup(a => a.PublicGetAsync<PublicStoreDto>($"/api/public/stores/{subdomain}", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Centro", Subdomain = subdomain, CurrencySymbol = "$", CurrencyCode = "ARS" });

        var service = BuildService(api, cache);

        var result = await service.GetPublicStoreAsync(subdomain);

        Assert.False(result.IsError);
        Assert.NotNull(result.Data);
        Assert.Equal("ARS", result.Data!.CurrencyCode);
        // The by-subdomain endpoint maps through PublicStoreMapper: full public shape.
        Assert.IsType<PublicStoreDto>(result.Data);
        api.Verify(a => a.PublicGetAsync<PublicStoreDto>($"/api/public/stores/{subdomain}", It.IsAny<CancellationToken>()), Times.Once);
    }
}
