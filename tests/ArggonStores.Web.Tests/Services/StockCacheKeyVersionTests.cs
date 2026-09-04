using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Tests.Services;

public class StockCacheKeyVersionTests
{
    private static PaginatedResponse<ProductDto> PageWith(string name) => new()
    {
        Items = new List<ProductDto> { new() { Name = name } },
        TotalCount = 1,
        Page = 1,
        PageSize = 20
    };

    [Fact]
    public void Products_WithVersion_EmbedsVersionBeforeParams()
    {
        var key = QueryKeys.Products(new { page = 1 }, "v1");
        Assert.Equal("products:v1:page=1", key);
    }

    [Fact]
    public void Product_WithVersion_EmbedsVersion()
    {
        var id = Guid.NewGuid();
        Assert.Equal($"product:{id}:v1", QueryKeys.Product(id, null, "v1"));
    }

    [Fact]
    public void Product_WithStoreAndVersion_EmbedsVersion()
    {
        var id = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        Assert.Equal($"product:{id}:{storeId}:v1", QueryKeys.Product(id, storeId, "v1"));
    }

    [Fact]
    public void ProductByBarcode_WithVersion_EmbedsVersion()
    {
        Assert.Equal("product:barcode:750123:v1", QueryKeys.ProductByBarcode("750123", null, "v1"));
    }

    [Fact]
    public void TopSelling_WithVersion_EmbedsVersionBeforeStore()
    {
        var storeId = Guid.NewGuid();
        Assert.Equal($"top-selling:v1:{storeId}", QueryKeys.TopSelling(storeId, "v1"));
    }

    [Fact]
    public void Catalog_WithVersion_EmbedsPageSizeAndVersion()
    {
        Assert.Equal("products:catalog:1:100:v1", QueryKeys.Catalog(page: 1, pageSize: 100, version: "v1"));
        Assert.Equal("products:catalog:2:50:v1", QueryKeys.Catalog(page: 2, pageSize: 50, version: "v1"));
    }

    [Fact]
    public void Dashboard_WithVersion_EmbedsVersionBeforeStore()
    {
        var storeId = Guid.NewGuid();
        Assert.Equal($"dashboard:stats:v1:{storeId}", QueryKeys.Dashboard(storeId, "v1"));
    }

    [Fact]
    public void StoreProducts_WithVersion_EmbedsVersion()
    {
        var storeId = Guid.NewGuid();
        Assert.Equal($"store:{storeId}:products:v1", QueryKeys.StoreProducts(storeId, "v1"));
    }

    [Fact]
    public void StoreInventory_WithVersion_EmbedsVersion()
    {
        var storeId = Guid.NewGuid();
        Assert.Equal($"store:{storeId}:inventory:v1", QueryKeys.StoreInventory(storeId, "v1"));
    }

    [Fact]
    public void StockKeys_WithoutVersion_KeepLegacyShape()
    {
        var storeId = Guid.NewGuid();
        Assert.Equal("products", QueryKeys.Products());
        Assert.Equal("products:page=1", QueryKeys.Products(new { page = 1 }));
        Assert.Equal("products:page=1", QueryKeys.Products(new { page = 1 }, ""));
        Assert.Equal($"product:{storeId}", QueryKeys.Product(storeId));
        Assert.Equal("product:barcode:750123", QueryKeys.ProductByBarcode("750123"));
        Assert.Equal("top-selling", QueryKeys.TopSelling());
        Assert.Equal("products:catalog:1:100", QueryKeys.Catalog());
        Assert.Equal("dashboard:stats", QueryKeys.Dashboard());
        Assert.Equal($"store:{storeId}:products", QueryKeys.StoreProducts(storeId));
        Assert.Equal($"store:{storeId}:inventory", QueryKeys.StoreInventory(storeId));
    }

    [Fact]
    public void Products_VersionChange_YieldsDifferentKey()
    {
        Assert.NotEqual(
            QueryKeys.Products(new { page = 1 }, "v1"),
            QueryKeys.Products(new { page = 1 }, "v2"));
    }

    [Fact]
    public void NonStockKeys_DoNotEmbedVersion()
    {
        var storeId = Guid.NewGuid();
        Assert.DoesNotContain("v1", QueryKeys.Sales(new { page = 1, storeId }));
        Assert.DoesNotContain("v1", QueryKeys.SalesStats(storeId));
        Assert.DoesNotContain("v1", QueryKeys.Sale(Guid.NewGuid(), storeId));
        Assert.DoesNotContain("v1", QueryKeys.Orders(new { page = 1 }));
        Assert.DoesNotContain("v1", QueryKeys.Order(Guid.NewGuid()));
        Assert.DoesNotContain("v1", QueryKeys.Categories());
        Assert.DoesNotContain("v1", QueryKeys.Category(Guid.NewGuid()));
        Assert.DoesNotContain("v1", QueryKeys.Stores());
        Assert.DoesNotContain("v1", QueryKeys.Store(storeId));
    }

    [Fact]
    public async Task GetProductsAsync_EmbedsStockVersionInCacheKey()
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("v123");

        var cache = new Mock<IQueryCacheService>();
        cache.Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<PaginatedResponse<ProductDto>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<PaginatedResponse<ProductDto>>.FromCache(PageWith("X"), isStale: false));

        var service = new ProductService(new Mock<IApiClient>().Object, cache.Object, version.Object, auth.Object, new Mock<IBroadcastChannelService>().Object);

        await service.GetProductsAsync();

        cache.Verify(c => c.GetOrFetchAsync(
            It.Is<string>(k => k.Contains("v123")),
            It.IsAny<Func<Task<PaginatedResponse<ProductDto>>>>(),
            It.IsAny<QueryOptions?>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetProductsAsync_VersionChange_RefetchesFromApi()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        var version = new Mock<IStockVersionService>();
        version.SetupSequence(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("v1")
            .ReturnsAsync("v2");

        api.SetupSequence(a => a.GetAsync<PaginatedResponse<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PageWith("First Fetch"))
            .ReturnsAsync(PageWith("Second Fetch"));

        var service = new ProductService(api.Object, cache, version.Object, auth.Object, new Mock<IBroadcastChannelService>().Object);

        var first = await service.GetProductsAsync();
        var second = await service.GetProductsAsync();

        Assert.Equal("First Fetch", first.Data!.Items[0].Name);
        Assert.Equal("Second Fetch", second.Data!.Items[0].Name);
    }

    [Fact]
    public async Task GetProductsAsync_SameVersion_UsesCachedValue()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("v1");

        api.SetupSequence(a => a.GetAsync<PaginatedResponse<ProductDto>>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PageWith("First Fetch"))
            .ReturnsAsync(PageWith("Second Fetch"));

        var service = new ProductService(api.Object, cache, version.Object, auth.Object, new Mock<IBroadcastChannelService>().Object);

        var first = await service.GetProductsAsync();
        var second = await service.GetProductsAsync();

        Assert.Equal("First Fetch", first.Data!.Items[0].Name);
        Assert.Equal("First Fetch", second.Data!.Items[0].Name);
    }

    [Fact]
    public async Task GetStatsAsync_EmbedsStockVersionInCacheKey()
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("v123");

        var cache = new Mock<IQueryCacheService>();
        cache.Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<DashboardStatsResponse>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<DashboardStatsResponse>.FromCache(new DashboardStatsResponse(), isStale: false));

        var service = new DashboardService(new Mock<IApiClient>().Object, cache.Object, version.Object, auth.Object);

        await service.GetStatsAsync();

        cache.Verify(c => c.GetOrFetchAsync(
            It.Is<string>(k => k.Contains("v123")),
            It.IsAny<Func<Task<DashboardStatsResponse>>>(),
            It.IsAny<QueryOptions?>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStoreProductsAsync_EmbedsStockVersionInCacheKey()
    {
        var storeId = Guid.NewGuid();
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("v123");

        var cache = new Mock<IQueryCacheService>();
        cache.Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<List<ProductDto>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<List<ProductDto>>.FromCache(new List<ProductDto>(), isStale: false));

        var storeCache = new StoreCacheService(cache.Object, version.Object, new Mock<IBroadcastChannelService>().Object);
        var service = new StoreProductClientService(new Mock<IApiClient>().Object, storeCache);

        await service.GetStoreProductsAsync(storeId);

        cache.Verify(c => c.GetOrFetchAsync(
            It.Is<string>(k => k.Contains("v123")),
            It.IsAny<Func<Task<List<ProductDto>>>>(),
            It.IsAny<QueryOptions?>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStoreInventoryAsync_EmbedsStockVersionInCacheKey()
    {
        var storeId = Guid.NewGuid();
        var version = new Mock<IStockVersionService>();
        version.Setup(v => v.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync("v123");

        var cache = new Mock<IQueryCacheService>();
        cache.Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<List<InventoryDto>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<List<InventoryDto>>.FromCache(new List<InventoryDto>(), isStale: false));

        var storeCache = new StoreCacheService(cache.Object, version.Object, new Mock<IBroadcastChannelService>().Object);
        var service = new StoreInventoryClientService(new Mock<IApiClient>().Object, storeCache);

        await service.GetStoreInventoryAsync(storeId);

        cache.Verify(c => c.GetOrFetchAsync(
            It.Is<string>(k => k.Contains("v123")),
            It.IsAny<Func<Task<List<InventoryDto>>>>(),
            It.IsAny<QueryOptions?>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetAsync_FetchesAndCachesVersion()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();
        var storeId = Guid.NewGuid();
        api.SetupSequence(a => a.GetAsync<StockVersionResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StockVersionResponse { StockVersion = "v1" })
            .ReturnsAsync(new StockVersionResponse { StockVersion = "v2" });

        var service = new StockVersionService(api.Object, cache, new Mock<IBroadcastChannelService>().Object, new Mock<IAuthState>().Object);

        var first = await service.GetAsync(storeId);
        var second = await service.GetAsync(storeId);

        Assert.Equal("v1", first);
        Assert.Equal("v1", second);
        Assert.True(cache.IsCached($"stock:version:{storeId}"));
        api.Verify(a => a.GetAsync<StockVersionResponse>($"/api/stores/{storeId}/version", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetAsync_ApiFailure_ReturnsZeroAndDoesNotThrow()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();
        api.Setup(a => a.GetAsync<StockVersionResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var service = new StockVersionService(api.Object, cache, new Mock<IBroadcastChannelService>().Object, new Mock<IAuthState>().Object);

        var result = await service.GetAsync(Guid.NewGuid());

        Assert.Equal("0", result);
    }

    [Fact]
    public async Task GetAsync_NullStoreId_ReturnsZeroWithoutApiCall()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();

        var service = new StockVersionService(api.Object, cache, new Mock<IBroadcastChannelService>().Object, new Mock<IAuthState>().Object);

        var result = await service.GetAsync(null);

        Assert.Equal("0", result);
        api.Verify(a => a.GetAsync<StockVersionResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invalidate_RemovesCachedVersion_NextReadRefetches()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        var api = new Mock<IApiClient>();
        var storeId = Guid.NewGuid();
        api.SetupSequence(a => a.GetAsync<StockVersionResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StockVersionResponse { StockVersion = "v1" })
            .ReturnsAsync(new StockVersionResponse { StockVersion = "v2" });

        var service = new StockVersionService(api.Object, cache, new Mock<IBroadcastChannelService>().Object, new Mock<IAuthState>().Object);

        Assert.Equal("v1", await service.GetAsync(storeId));
        service.Invalidate(storeId);
        Assert.Equal("v2", await service.GetAsync(storeId));
        api.Verify(a => a.GetAsync<StockVersionResponse>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
