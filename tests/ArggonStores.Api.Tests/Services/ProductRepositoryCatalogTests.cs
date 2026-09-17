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

public class ProductRepositoryCatalogTests : IClassFixture<PostgreSqlDatabaseFixture<ProductRepositoryCatalogTests>>
{
    private readonly PostgreSqlDatabaseFixture<ProductRepositoryCatalogTests> _fixture;

    public ProductRepositoryCatalogTests(PostgreSqlDatabaseFixture<ProductRepositoryCatalogTests> fixture)
    {
        _fixture = fixture;
    }

    private static IDistributedCache CreateCache() =>
        new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()), NullLoggerFactory.Instance);

    [Fact]
    public async Task GetCatalogPaginatedAsync_PagesActiveProducts()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);

        context.Products.AddRange(
            new Product(Guid.NewGuid(), "111", "Milk", null, UnitType.Unit, 0.1m, category.Id, now, true),
            new Product(Guid.NewGuid(), "222", "Bread", null, UnitType.Unit, 0.1m, category.Id, now, true),
            new Product(Guid.NewGuid(), "333", "Eggs", null, UnitType.Unit, 0.1m, category.Id, now, true),
            new Product(Guid.NewGuid(), "444", "Butter", null, UnitType.Unit, 0.1m, category.Id, now, false)); // inactive -> excluded
        context.SaveChanges();

        var repo = new ProductRepository(context, CreateCache());

        var (items, totalCount) = await repo.GetCatalogPaginatedAsync(1, 2);

        Assert.Equal(3, totalCount); // only active products
        Assert.Equal(2, items.Count);
        Assert.All(items, p => Assert.True(p.IsActive));
    }

    [Fact]
    public async Task GetCatalogPaginatedAsync_SecondPage_NoOverlap()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);
        context.Products.AddRange(
            new Product(Guid.NewGuid(), "111", "Milk", null, UnitType.Unit, 0.1m, category.Id, now, true),
            new Product(Guid.NewGuid(), "222", "Bread", null, UnitType.Unit, 0.1m, category.Id, now, true),
            new Product(Guid.NewGuid(), "333", "Eggs", null, UnitType.Unit, 0.1m, category.Id, now, true));
        context.SaveChanges();

        var repo = new ProductRepository(context, CreateCache());

        var (page1, _) = await repo.GetCatalogPaginatedAsync(1, 2);
        var (page2, _) = await repo.GetCatalogPaginatedAsync(2, 2);

        Assert.Equal(2, page1.Count);
        Assert.Single(page2);
        Assert.Empty(page1.Select(p => p.Id).Intersect(page2.Select(p => p.Id)));
    }

    [Fact]
    public async Task GetCatalogAsync_CacheReadThrows_DegradesToDatabase()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);
        context.Products.Add(new Product(Guid.NewGuid(), "111", "Milk", null, UnitType.Unit, 0.1m, category.Id, now, true));
        context.SaveChanges();

        var failingCache = new FailingDistributedCache();
        var repo = new ProductRepository(context, failingCache);

        var products = await repo.GetCatalogAsync();

        Assert.Single(products);
        Assert.Equal(1, failingCache.ReadAttempts); // the read was attempted and threw
    }

    [Fact]
    public async Task GetAllAsync_CacheReadThrows_DegradesToDatabase()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);
        context.Products.Add(new Product(Guid.NewGuid(), "222", "Bread", null, UnitType.Unit, 0.1m, category.Id, now, true));
        context.SaveChanges();

        var repo = new ProductRepository(context, new FailingDistributedCache());

        var products = await repo.GetAllAsync();

        Assert.Single(products);
    }

    [Fact]
    public async Task GetCatalogAsync_CacheHealthy_HitBehaviorUnchanged()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);
        context.Products.Add(new Product(Guid.NewGuid(), "333", "Eggs", null, UnitType.Unit, 0.1m, category.Id, now, true));
        context.SaveChanges();

        var cache = CreateCache();
        var repo = new ProductRepository(context, cache);

        var first = await repo.GetCatalogAsync();
        // Mutate the DB directly; the cached entry must still serve the second read.
        var eggs = context.Products.Single(p => p.Barcode == "333");
        eggs.Update("333", "Eggs Renamed", null, eggs.UnitType, eggs.TaxRate, eggs.CategoryId);
        context.SaveChanges();

        var second = await repo.GetCatalogAsync();

        Assert.Equal(first.Select(p => p.Id), second.Select(p => p.Id));
        Assert.All(second, p => Assert.Equal("Eggs", p.Name)); // stale cached name served
    }

    // --- Tolerant cache write degradation (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure) ---

    [Fact]
    public async Task GetCatalogAsync_CacheWriteThrows_ReturnsDbResultAndRetriesBounded()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var now = DateTime.UtcNow;
        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);
        context.Products.Add(new Product(Guid.NewGuid(), "111", "Milk", null, UnitType.Unit, 0.1m, category.Id, now, true));
        context.SaveChanges();

        var failingCache = new WriteFailingDistributedCache();
        var logger = new CapturingLogger<ProductRepository>();
        var repo = new ProductRepository(context, failingCache, logger);

        // The DB read succeeded; the failing cache fill must not fail the read.
        var products = await repo.GetCatalogAsync();

        Assert.Single(products);
        Assert.Equal(3, failingCache.SetAttempts); // initial attempt + 2 retries
        var error = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
        Assert.Contains("60 seconds", error.Message);
    }

    [Fact]
    public async Task InvalidateProductCacheAsync_CacheWriteThrows_DoesNotThrowRetriesBoundedAndLogsError()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var failingCache = new WriteFailingDistributedCache();
        var logger = new CapturingLogger<ProductRepository>();
        var repo = new ProductRepository(context, failingCache, logger);

        // Callers invalidate only after their mutation has committed; a cache
        // outage must not fail the operation.
        await repo.InvalidateProductCacheAsync();

        Assert.Equal(6, failingCache.RemoveAttempts); // 2 keys x (initial attempt + 2 retries)
        Assert.Contains("cache:products:catalog", failingCache.RemoveKeys);
        Assert.Contains("cache:products:all", failingCache.RemoveKeys);
        var errors = logger.Entries.Where(e => e.Level == LogLevel.Error).ToList();
        Assert.Equal(2, errors.Count); // one alert per failed key
        Assert.All(errors, e => Assert.Contains("60 seconds TTL", e.Message));
        Assert.Contains(errors, e => e.Message.Contains("cache:products:catalog"));
        Assert.Contains(errors, e => e.Message.Contains("cache:products:all"));
    }
}
