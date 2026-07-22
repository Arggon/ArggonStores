using ArggonStores.Shared;
using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Controllers;

public static class TestCache
{
    public static readonly IDistributedCache Instance = new MemoryDistributedCache(
        Options.Create(new MemoryDistributedCacheOptions()));
}

public class StoreProductPriceServiceTests
{
    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var context = new PosDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    [Fact]
    public async Task GetPriceAsync_WithStorePrice_ReturnsStorePrice()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        context.StoreProductPrices.Add(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            Price = 15.00m,
            UpdatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var price = await resolver.GetPriceAsync(product.Id, store.Id);

        Assert.Equal(15.00m, price);
    }

    [Fact]
    public async Task GetPriceAsync_WithoutStorePrice_ReturnsBasePrice()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var price = await resolver.GetPriceAsync(product.Id, store.Id);

        Assert.Equal(10.00m, price);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_CreatesPriceAndHistory()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = true,
            AddedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var storeProductPriceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var productRepo = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo = new StoreProductRepository(context);
        var userRepo = new UserRepository(context);
        var uow = new UnitOfWork(context);
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow);
        var userId = Guid.NewGuid();
        var result = await service.UpdateStoreProductPriceAsync(store.Id, product.Id, 20.00m, userId);

        Assert.Equal(20.00m, result.Price);

        var history = await context.ProductPriceHistories
            .Where(h => h.StoreId == store.Id && h.ProductId == product.Id)
            .ToListAsync();

        Assert.Single(history);
        Assert.Equal(20.00m, history[0].Price);
        Assert.Equal(userId, history[0].ChangedByUserId);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_UpdatesExistingPriceAndCreatesHistory()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = true,
            AddedAt = DateTime.UtcNow
        });
        context.StoreProductPrices.Add(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            Price = 15.00m,
            UpdatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var storeProductPriceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var productRepo = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo = new StoreProductRepository(context);
        var userRepo = new UserRepository(context);
        var uow = new UnitOfWork(context);
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow);
        var result = await service.UpdateStoreProductPriceAsync(store.Id, product.Id, 25.00m);

        Assert.Equal(25.00m, result.Price);

        var history = await context.ProductPriceHistories
            .Where(h => h.StoreId == store.Id && h.ProductId == product.Id)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        Assert.Single(history);
        Assert.Equal(25.00m, history[0].Price);
        Assert.Null(history[0].ChangedByUserId);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_ProductNotLinkedToStore_ThrowsException()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var storeProductPriceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var productRepo = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo = new StoreProductRepository(context);
        var userRepo = new UserRepository(context);
        var uow = new UnitOfWork(context);
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateStoreProductPriceAsync(store.Id, product.Id, 20.00m));
    }

    [Fact]
    public async Task GetPriceHistoryAsync_ReturnsHistoryInDescendingOrder()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = true,
            AddedAt = DateTime.UtcNow
        });
        context.ProductPriceHistories.AddRange(
            new ProductPriceHistory
            {
                Id = Guid.NewGuid(),
                StoreId = store.Id,
                ProductId = product.Id,
                Price = 10.00m,
                ChangedAt = DateTime.UtcNow.AddHours(-2)
            },
            new ProductPriceHistory
            {
                Id = Guid.NewGuid(),
                StoreId = store.Id,
                ProductId = product.Id,
                Price = 15.00m,
                ChangedAt = DateTime.UtcNow.AddHours(-1)
            },
            new ProductPriceHistory
            {
                Id = Guid.NewGuid(),
                StoreId = store.Id,
                ProductId = product.Id,
                Price = 20.00m,
                ChangedAt = DateTime.UtcNow
            }
        );
        await context.SaveChangesAsync();

        var storeProductPriceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var productRepo = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo = new StoreProductRepository(context);
        var userRepo = new UserRepository(context);
        var uow = new UnitOfWork(context);
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow);
        var history = await service.GetPriceHistoryAsync(store.Id, product.Id);

        Assert.Equal(3, history.Count);
        Assert.True(history[0].ChangedAt >= history[1].ChangedAt);
        Assert.True(history[1].ChangedAt >= history[2].ChangedAt);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_InactiveLink_ThrowsException()
    {
        using var context = CreateContext();
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Stores.Add(store);
        context.Products.Add(product);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = false,
            AddedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var storeProductPriceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var productRepo = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo = new StoreProductRepository(context);
        var userRepo = new UserRepository(context);
        var uow = new UnitOfWork(context);
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateStoreProductPriceAsync(store.Id, product.Id, 20.00m));
    }

    [Fact]
    public async Task UpdateAsync_BasePriceChange_LogsHistory()
    {
        using var context = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = category.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var productRepo2 = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo2 = new StoreProductRepository(context);
        var inventoryRepo2 = new StoreInventoryRepository(context);
        var priceRepo2 = new StoreProductPriceRepository(context);
        var categoryRepo = new CategoryRepository(context);
        var uow2 = new UnitOfWork(context);
        var service = new ProductService(productRepo2, storeProductRepo2, inventoryRepo2, priceRepo2, categoryRepo, uow2);
        var userId = Guid.NewGuid();

        var updated = await service.UpdateAsync(product.Id, new UpdateProductRequest
        {
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = 25.00m,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId
        }, userId);

        Assert.NotNull(updated);
        Assert.Equal(25.00m, updated.Price);

        var history = await context.ProductPriceHistories
            .Where(h => h.ProductId == product.Id && h.StoreId == null)
            .ToListAsync();

        Assert.Single(history);
        Assert.Equal(25.00m, history[0].Price);
        Assert.Equal(userId, history[0].ChangedByUserId);
    }

    [Fact]
    public async Task UpdateAsync_SamePrice_DoesNotLogHistory()
    {
        using var context = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = category.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var productRepo2 = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo2 = new StoreProductRepository(context);
        var inventoryRepo2 = new StoreInventoryRepository(context);
        var priceRepo2 = new StoreProductPriceRepository(context);
        var categoryRepo = new CategoryRepository(context);
        var uow2 = new UnitOfWork(context);
        var service = new ProductService(productRepo2, storeProductRepo2, inventoryRepo2, priceRepo2, categoryRepo, uow2);

        var updated = await service.UpdateAsync(product.Id, new UpdateProductRequest
        {
            Barcode = product.Barcode,
            Name = "Updated Name",
            Description = product.Description,
            Price = 10.00m,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId
        });

        Assert.NotNull(updated);
        Assert.Equal("Updated Name", updated.Name);

        var history = await context.ProductPriceHistories
            .Where(h => h.ProductId == product.Id && h.StoreId == null)
            .ToListAsync();

        Assert.Empty(history);
    }

    [Fact]
    public async Task SelectProductsAsync_ReactivateInactiveLink_CreatesPriceAndInventoryRows()
    {
        using var context = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = "Test Store",
            Subdomain = "test",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test Product",
            Price = 10.00m,
            UnitType = UnitType.Unit,
            CategoryId = category.Id,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Categories.Add(category);
        context.Stores.Add(store);
        context.Products.Add(product);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = false,
            AddedAt = DateTime.UtcNow.AddDays(-7)
        });
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var spRepo = new StoreProductRepository(context);
        var invRepo = new StoreInventoryRepository(context);
        var priceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var prodRepo = new ProductRepository(context, TestCache.Instance);
        var uow = new UnitOfWork(context);
        var service = new StoreProductService(spRepo, invRepo, priceRepo, storeRepo, prodRepo, uow);

        var result = await service.SelectProductsAsync(store.Id, new SelectProductsRequest
        {
            ProductIds = [product.Id]
        });

        Assert.Single(result);

        var priceRow = await context.StoreProductPrices
            .FirstOrDefaultAsync(sp => sp.StoreId == store.Id && sp.ProductId == product.Id);
        Assert.NotNull(priceRow);
        Assert.Equal(10.00m, priceRow.Price);

        var inventoryRow = await context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == store.Id && si.ProductId == product.Id);
        Assert.NotNull(inventoryRow);
        Assert.Equal(0, inventoryRow.Stock);
    }
}
