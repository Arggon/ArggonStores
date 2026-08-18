using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Services;

public class MarketplaceSearchRepositoryTests
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-0000-0000-0000-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-0000-0000-0000-bbbbbbbbbbbb");

    [Fact]
    public async Task SearchAsync_PaginatesAtProductLevel_WithTotalCount()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase($"MarketplaceDb_{Guid.NewGuid()}")
            .Options;
        using var context = new PosDbContext(options);
        Seed(context);

        var repo = new MarketplaceSearchRepository(context);

        var page = await repo.SearchAsync("milk", 1, 10);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.Items.Count);

        var almond = page.Items.Single(i => i.ProductName == "Almond Milk");
        var almondStore = Assert.Single(almond.Stores);
        Assert.Equal(StoreBId, almondStore.StoreId);

        var fresh = page.Items.Single(i => i.ProductName == "Fresh Milk 1L");
        Assert.Single(fresh.Stores); // only the stocked, priced store
    }

    [Fact]
    public async Task SearchAsync_PagesOneAtATime()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase($"MarketplacePageDb_{Guid.NewGuid()}")
            .Options;
        using var context = new PosDbContext(options);
        Seed(context);

        var repo = new MarketplaceSearchRepository(context);

        var first = await repo.SearchAsync("milk", 1, 1);
        var second = await repo.SearchAsync("milk", 2, 1);

        Assert.Equal(2, first.TotalCount);
        Assert.Equal(2, second.TotalCount);
        Assert.Single(first.Items);
        Assert.Single(second.Items);
        Assert.NotEqual(first.Items[0].ProductId, second.Items[0].ProductId);
    }

    [Fact]
    public async Task SearchAsync_ExcludesInactiveAndOutOfStockProducts()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase($"MarketplaceFilterDb_{Guid.NewGuid()}")
            .Options;
        using var context = new PosDbContext(options);
        Seed(context);

        var repo = new MarketplaceSearchRepository(context);

        // "Bread" has no stocked store; inactive products are excluded too.
        var bread = await repo.SearchAsync("bread", 1, 10);
        Assert.Equal(0, bread.TotalCount);

        var all = await repo.SearchAsync("milk", 1, 100);
        Assert.Equal(2, all.TotalCount);
    }

    private static void Seed(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var storeA = new Store(StoreAId, "Store A", "Addr", null, null, null, null, 10.0, 10.0, "a", now);
        var storeB = new Store(StoreBId, "Store B", "Addr", null, null, null, null, null, null, "b", now);
        context.Stores.AddRange(storeA, storeB);

        var category = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        context.Categories.Add(category);

        var freshMilk = new Product(Guid.NewGuid(), "111", "Fresh Milk 1L", null, UnitType.Unit, 0.1m, category.Id, now, true);
        var almondMilk = new Product(Guid.NewGuid(), "222", "Almond Milk", null, UnitType.Unit, 0.1m, category.Id, now, true);
        var bread = new Product(Guid.NewGuid(), "333", "Bread", null, UnitType.Unit, 0.1m, category.Id, now, true);
        var inactiveMilk = new Product(Guid.NewGuid(), "444", "Fresh Milk 2L", null, UnitType.Unit, 0.1m, category.Id, now, false);
        context.Products.AddRange(freshMilk, almondMilk, bread, inactiveMilk);

        context.StoreProducts.AddRange(
            new StoreProduct { Id = Guid.NewGuid(), StoreId = StoreAId, ProductId = freshMilk.Id, IsActive = true, AddedAt = now },
            new StoreProduct { Id = Guid.NewGuid(), StoreId = StoreAId, ProductId = inactiveMilk.Id, IsActive = true, AddedAt = now },
            new StoreProduct { Id = Guid.NewGuid(), StoreId = StoreBId, ProductId = almondMilk.Id, IsActive = true, AddedAt = now },
            new StoreProduct { Id = Guid.NewGuid(), StoreId = StoreAId, ProductId = bread.Id, IsActive = true, AddedAt = now });

        context.StoreInventories.AddRange(
            new StoreInventory(Guid.NewGuid(), StoreAId, freshMilk.Id, 5m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreBId, freshMilk.Id, 0m, 10, now),   // no stock in B
            new StoreInventory(Guid.NewGuid(), StoreBId, almondMilk.Id, 3m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreAId, bread.Id, 0m, 10, now));     // out of stock

        context.StoreProductPrices.AddRange(
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreAId, ProductId = freshMilk.Id, Price = 1.5m, UpdatedAt = now },
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreBId, ProductId = almondMilk.Id, Price = 2m, UpdatedAt = now },
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreAId, ProductId = bread.Id, Price = 1m, UpdatedAt = now });

        context.SaveChanges();
    }
}
