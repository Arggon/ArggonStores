using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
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
}
