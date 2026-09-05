namespace ArggonStores.Web.Tests.Services;

public class StockVersionInvalidationTests
{
    private static (Guid StoreId, Mock<IApiClient> Api, Mock<IQueryCacheService> Cache, Mock<IStockVersionService> Version, Mock<IBroadcastChannelService> Broadcast, Mock<IAuthState> Auth) CreateProductHarness()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(storeId.ToString());
        return (storeId, api, cache, version, broadcast, auth);
    }

    private static ProductService CreateProductService((Guid StoreId, Mock<IApiClient> Api, Mock<IQueryCacheService> Cache, Mock<IStockVersionService> Version, Mock<IBroadcastChannelService> Broadcast, Mock<IAuthState> Auth) h)
        => new(h.Api.Object, h.Cache.Object, h.Version.Object, h.Auth.Object, h.Broadcast.Object);

    private static StoreCacheService CreateStoreCacheService(Mock<IQueryCacheService> cache, Mock<IStockVersionService> version, Mock<IBroadcastChannelService> broadcast)
        => new(cache.Object, version.Object, broadcast.Object);

    private static SaleService CreateSaleService(Guid storeId, Mock<IApiClient> api, Mock<IQueryCacheService> cache, Mock<IStockVersionService> version, Mock<IBroadcastChannelService> broadcast)
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(storeId.ToString());
        return new SaleService(api.Object, cache.Object, version.Object, auth.Object, broadcast.Object);
    }

    [Fact]
    public async Task CreateProductAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var h = CreateProductHarness();
        h.Api.Setup(a => a.PostAsync<ProductDetailDto>("/api/products", It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ProductDetailDto());
        var service = CreateProductService(h);

        var result = await service.CreateProductAsync(new CreateProductRequest());

        Assert.NotNull(result);
        h.Version.Verify(v => v.Invalidate(h.StoreId), Times.Once);
        h.Broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        h.Cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProductAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var h = CreateProductHarness();
        var id = Guid.NewGuid();
        h.Api.Setup(a => a.PutAsync<ProductDetailDto>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ProductDetailDto());
        var service = CreateProductService(h);

        var result = await service.UpdateProductAsync(id, new UpdateProductRequest());

        Assert.NotNull(result);
        h.Version.Verify(v => v.Invalidate(h.StoreId), Times.Once);
        h.Broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        h.Cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DeleteProductAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var h = CreateProductHarness();
        h.Api.Setup(a => a.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var service = CreateProductService(h);

        await service.DeleteProductAsync(Guid.NewGuid());

        h.Version.Verify(v => v.Invalidate(h.StoreId), Times.Once);
        h.Broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        h.Cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CreateProductAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var h = CreateProductHarness();
        h.Api.Setup(a => a.PostAsync<ProductDetailDto>("/api/products", It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var service = CreateProductService(h);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateProductAsync(new CreateProductRequest()));

        h.Version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        h.Broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProductAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var h = CreateProductHarness();
        h.Api.Setup(a => a.PutAsync<ProductDetailDto>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var service = CreateProductService(h);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateProductAsync(Guid.NewGuid(), new UpdateProductRequest()));

        h.Version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        h.Broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DeleteProductAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var h = CreateProductHarness();
        h.Api.Setup(a => a.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var service = CreateProductService(h);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteProductAsync(Guid.NewGuid()));

        h.Version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        h.Broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        h.Cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AddStoreProductAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<object>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new object());
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StoreProductClientService(api.Object, storeCache);

        await service.AddStoreProductAsync(storeId, Guid.NewGuid());

        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
        cache.Verify(c => c.InvalidateByPrefix(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AddStoreProductsAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<List<ProductDto>>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<ProductDto>());
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StoreProductClientService(api.Object, storeCache);

        var result = await service.AddStoreProductsAsync(storeId, new List<Guid>());

        Assert.NotNull(result);
        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveStoreProductAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StoreProductClientService(api.Object, storeCache);

        await service.RemoveStoreProductAsync(storeId, Guid.NewGuid());

        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateInventoryAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PutAsync<object>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new object());
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StoreInventoryClientService(api.Object, storeCache);

        await service.UpdateInventoryAsync(storeId, Guid.NewGuid(), new UpdateInventoryDto());

        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_Success_InvalidatesVersionAndBroadcastsStockChanged()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PutAsync<object>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new object());
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StorePricingClientService(api.Object, storeCache);

        await service.UpdateStoreProductPriceAsync(storeId, Guid.NewGuid(), new UpdateStoreProductPriceRequest());

        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AddStoreProductAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<object>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StoreProductClientService(api.Object, storeCache);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddStoreProductAsync(storeId, Guid.NewGuid()));

        version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PutAsync<object>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var storeCache = CreateStoreCacheService(cache, version, broadcast);
        var service = new StorePricingClientService(api.Object, storeCache);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateStoreProductPriceAsync(storeId, Guid.NewGuid(), new UpdateStoreProductPriceRequest()));

        version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CreateSaleAsync_Success_InvalidatesVersionBroadcastsAndKeepsSalesInvalidation()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<CreateSaleResponse>("/api/sales", It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CreateSaleResponse());
        var service = CreateSaleService(storeId, api, cache, version, broadcast);

        var result = await service.CreateSaleAsync(new CreateSaleRequest());

        Assert.False(result.IsError);
        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.InvalidateByPrefix("sales"), Times.Once);
    }

    [Fact]
    public async Task CreateSaleAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<CreateSaleResponse>("/api/sales", It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var service = CreateSaleService(storeId, api, cache, version, broadcast);

        var result = await service.CreateSaleAsync(new CreateSaleRequest());

        Assert.True(result.IsError);
        version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_Success_InvalidatesVersionBroadcastsAndClearsSales()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<CardPaymentResponse>("/api/sales/card-payment", It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CardPaymentResponse());
        var service = CreateSaleService(storeId, api, cache, version, broadcast);

        var result = await service.ProcessCardPaymentAsync(new CardPaymentRequest());

        Assert.False(result.IsError);
        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.InvalidateByPrefix("sales"), Times.Once);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_Failure_DoesNotInvalidateOrBroadcastOrClearSales()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<CardPaymentResponse>("/api/sales/card-payment", It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var service = CreateSaleService(storeId, api, cache, version, broadcast);

        var result = await service.ProcessCardPaymentAsync(new CardPaymentRequest());

        Assert.True(result.IsError);
        version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
        cache.Verify(c => c.InvalidateByPrefix("sales"), Times.Never);
    }

    [Fact]
    public async Task VoidSaleAsync_Success_InvalidatesVersionBroadcastsAndKeepsSalesInvalidation()
    {
        var storeId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<object>($"/api/sales/{saleId}/void", It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(new object());
        var service = CreateSaleService(storeId, api, cache, version, broadcast);

        await service.VoidSaleAsync(saleId);

        version.Verify(v => v.Invalidate(storeId), Times.Once);
        broadcast.Verify(b => b.PostMessageAsync("stock-changed"), Times.Once);
        cache.Verify(c => c.InvalidateByPrefix("sales"), Times.Once);
        cache.Verify(c => c.Remove(QueryKeys.Sale(saleId, storeId)), Times.Once);
    }

    [Fact]
    public async Task VoidSaleAsync_Failure_DoesNotInvalidateOrBroadcast()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var version = new Mock<IStockVersionService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        api.Setup(a => a.PostAsync<object>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var service = CreateSaleService(storeId, api, cache, version, broadcast);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.VoidSaleAsync(Guid.NewGuid()));

        version.Verify(v => v.Invalidate(It.IsAny<Guid?>()), Times.Never);
        broadcast.Verify(b => b.PostMessageAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void StockChangedBroadcast_InvalidatesCachedVersion()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(storeId.ToString());

        _ = new StockVersionService(api.Object, cache.Object, broadcast.Object, auth.Object);

        broadcast.Raise(b => b.OnMessage += null, "stock-changed");

        cache.Verify(c => c.Remove($"stock:version:{storeId}"), Times.Once);
    }

    [Fact]
    public void NonStockChangedBroadcast_DoesNotInvalidateVersion()
    {
        var storeId = Guid.NewGuid();
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(storeId.ToString());

        _ = new StockVersionService(api.Object, cache.Object, broadcast.Object, auth.Object);

        broadcast.Raise(b => b.OnMessage += null, "logged-out");

        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void StockChangedBroadcast_WithoutStoreId_DoesNothing()
    {
        var api = new Mock<IApiClient>();
        var cache = new Mock<IQueryCacheService>();
        var broadcast = new Mock<IBroadcastChannelService>();
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns((string?)null);

        _ = new StockVersionService(api.Object, cache.Object, broadcast.Object, auth.Object);

        broadcast.Raise(b => b.OnMessage += null, "stock-changed");

        cache.Verify(c => c.Remove(It.IsAny<string>()), Times.Never);
    }
}
