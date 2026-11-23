using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Repositories;









public class StorefrontProductRepositoryPagingTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontProductRepositoryPagingTests>>
{
    private readonly PostgreSqlDatabaseFixture<StorefrontProductRepositoryPagingTests> _fixture;

    public StorefrontProductRepositoryPagingTests(PostgreSqlDatabaseFixture<StorefrontProductRepositoryPagingTests> fixture)
    {
        _fixture = fixture;
    }




    [Fact]
    public async Task GetActiveWithStockAsync_StoreScoped_PriceFilterAppliesBeforePaging()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedCatalogAsync();

        await using var context = _fixture.CreateContext();
        var repository = new StorefrontProductRepository(context);

        var (page1, totalCount1) = await repository.GetActiveWithStockAsync(storeId, 1, 2);
        var (page2, totalCount2) = await repository.GetActiveWithStockAsync(storeId, 2, 2);

        Assert.Equal(3, totalCount1);
        Assert.Equal(2, page1.Count);
        Assert.All(page1, p => Assert.NotEqual("NoPrice Product", p.Name));
        Assert.Equal(new[] { "Alpha Product", "Bravo Product" }, page1.Select(p => p.Name));

        Assert.Equal(3, totalCount2);
        var last = Assert.Single(page2);
        Assert.Equal("Charlie Product", last.Name);
    }

    [Fact]
    public async Task GetActiveWithStockAsync_Unscoped_PriceFilterAppliesBeforePaging()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedCatalogAsync();

        await using var context = _fixture.CreateContext();
        var repository = new StorefrontProductRepository(context);

        var (page1, totalCount) = await repository.GetActiveWithStockAsync(null, 1, 2);



        Assert.Equal(3, totalCount);
        Assert.Equal(2, page1.Count);
        Assert.All(page1, p => Assert.NotEqual("NoPrice Product", p.Name));
        Assert.Equal(new[] { "Alpha Product", "Bravo Product" }, page1.Select(p => p.Name));
    }








    private async Task<Guid> SeedCatalogAsync()
    {
        var now = DateTime.UtcNow;
        var storeId = Guid.NewGuid();

        await using var context = _fixture.CreateContext();

        var categoryId = Guid.NewGuid();
        context.Categories.Add(new Category { Id = categoryId, Name = $"Paging Test Category {categoryId}" });
        context.Stores.Add(new Store(storeId, $"Paging Test Store {storeId}", "123 Paging Ave", null, null, null, null, null, null, $"paging-{storeId:N}", now));

        foreach (var (name, price) in new (string Name, decimal? Price)[]
                 {
                     ("Alpha Product", 1.00m),
                     ("Bravo Product", 2.00m),
                     ("Charlie Product", 3.00m),
                     ("NoPrice Product", null)
                 })
        {
            var productId = Guid.NewGuid();
            context.Products.Add(new Product(productId, productId.ToString("N")[..13], name, null, UnitType.Unit, 0m, categoryId, now, true));
            context.StoreProducts.Add(new StoreProduct { Id = Guid.NewGuid(), StoreId = storeId, ProductId = productId, AddedAt = now, IsActive = true });
            context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), storeId, productId, 10m, 0, now));
            if (price is { } p)
                context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = storeId, ProductId = productId, Price = p, UpdatedAt = now });
        }

        await context.SaveChangesAsync();
        return storeId;
    }
}
