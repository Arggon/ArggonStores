using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Fail-open degradation tests (bug-cache-read-failures-fail-requests-instead-of-degrading):
/// when IDistributedCache reads throw, price and stock-version resolution must
/// still succeed from the database instead of failing the request.
/// </summary>
public class CacheFailureDegradationTests : IClassFixture<PostgreSqlDatabaseFixture<CacheFailureDegradationTests>>
{
    private readonly PostgreSqlDatabaseFixture<CacheFailureDegradationTests> _fixture;

    public CacheFailureDegradationTests(PostgreSqlDatabaseFixture<CacheFailureDegradationTests> fixture)
    {
        _fixture = fixture;
    }

    private async Task<(Guid ProductId, Guid StoreId)> SeedProductPriceAsync(decimal price)
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var storeId = Guid.NewGuid();
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);
        context.Stores.Add(new Store(storeId, "Test Store", "", null, null, null, null, null, null, $"store-{storeId:N}", DateTime.UtcNow));
        var product = new Product(Guid.NewGuid(), "111", "Milk", null, UnitType.Unit, 0.1m, category.Id, DateTime.UtcNow, true);
        context.Products.Add(product);
        context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = storeId, ProductId = product.Id, Price = price, UpdatedAt = DateTime.UtcNow });
        context.SaveChanges();

        return (product.Id, storeId);
    }

    [Fact]
    public async Task GetPriceAsync_CacheReadThrows_ReturnsDbPrice()
    {
        var (productId, storeId) = await SeedProductPriceAsync(12.5m);
        await using var context = _fixture.CreateContext();

        var failingCache = new FailingDistributedCache();
        var resolver = new StoreProductPriceResolver(context, failingCache);

        var price = await resolver.GetPriceAsync(productId, storeId);

        Assert.Equal(12.5m, price);
        Assert.Equal(1, failingCache.ReadAttempts); // cache read attempted, threw, degraded
    }

    [Fact]
    public async Task GetPricesAsync_CacheReadThrows_ReturnsDbPrices()
    {
        var (productId, storeId) = await SeedProductPriceAsync(7.25m);
        await using var context = _fixture.CreateContext();

        var failingCache = new FailingDistributedCache();
        var resolver = new StoreProductPriceResolver(context, failingCache);

        var prices = await resolver.GetPricesAsync([productId, Guid.NewGuid()], storeId);

        Assert.Equal(7.25m, prices[productId]);
        Assert.Equal(0m, prices.Values.Last());
    }

    [Fact]
    public async Task StockVersionService_GetAsync_CacheReadThrows_ReturnsDefaultVersion()
    {
        await _fixture.ResetDatabaseAsync();
        var service = new StockVersionService(new FailingDistributedCache());

        var version = await service.GetAsync(Guid.NewGuid());

        Assert.Equal("0", version);
    }

    [Fact]
    public async Task GetPriceAsync_CacheHealthy_HitBehaviorUnchanged()
    {
        var (productId, storeId) = await SeedProductPriceAsync(9.99m);
        await using var context = _fixture.CreateContext();

        var cache = new MemoryDistributedCache(
            Options.Create(new MemoryDistributedCacheOptions()),
            NullLoggerFactory.Instance);
        var resolver = new StoreProductPriceResolver(context, cache);

        var first = await resolver.GetPriceAsync(productId, storeId);
        // Change the DB price; the 30s cache entry must still serve the second read.
        var stored = context.StoreProductPrices.Single();
        stored.Price = 55m;
        context.SaveChanges();

        var second = await resolver.GetPriceAsync(productId, storeId);

        Assert.Equal(9.99m, first);
        Assert.Equal(9.99m, second);
    }

    // --- Tolerant cache write degradation (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure) ---

    [Fact]
    public async Task GetPriceAsync_CacheWriteThrows_ReturnsDbPriceAndRetriesBounded()
    {
        var (productId, storeId) = await SeedProductPriceAsync(4.5m);
        await using var context = _fixture.CreateContext();

        var failingCache = new WriteFailingDistributedCache();
        var logger = new CapturingLogger<StoreProductPriceResolver>();
        var resolver = new StoreProductPriceResolver(context, failingCache, logger);

        // The DB read succeeded; the failing cache fill must not fail the read.
        var price = await resolver.GetPriceAsync(productId, storeId);

        Assert.Equal(4.5m, price);
        Assert.Equal(3, failingCache.SetAttempts); // initial attempt + 2 retries
        var error = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
        Assert.Contains("30 seconds", error.Message);
    }

    [Fact]
    public async Task InvalidatePriceCacheAsync_CacheWriteThrows_DoesNotThrowRetriesBoundedAndLogsError()
    {
        var (productId, storeId) = await SeedProductPriceAsync(3.25m);
        await using var context = _fixture.CreateContext();

        var failingCache = new WriteFailingDistributedCache();
        var logger = new CapturingLogger<StoreProductPriceResolver>();
        var resolver = new StoreProductPriceResolver(context, failingCache, logger);

        // Callers invalidate only after their price mutation has committed; a
        // cache outage must not fail the operation.
        await resolver.InvalidatePriceCacheAsync(productId, storeId);

        Assert.Equal(3, failingCache.SetAttempts); // version bump: initial attempt + 2 retries
        Assert.Equal(3, failingCache.RemoveAttempts); // single-price key: initial attempt + 2 retries
        Assert.Contains($"cache:price:version:{storeId}", failingCache.SetKeys);
        Assert.Contains($"cache:price:{productId}:{storeId}", failingCache.RemoveKeys);
        var errors = logger.Entries.Where(e => e.Level == LogLevel.Error).ToList();
        Assert.Equal(2, errors.Count); // one for the version bump, one for the removal
        Assert.Contains(errors, e => e.Message.Contains("1 hour TTL"));
        Assert.Contains(errors, e => e.Message.Contains("30 seconds TTL"));
    }
}
