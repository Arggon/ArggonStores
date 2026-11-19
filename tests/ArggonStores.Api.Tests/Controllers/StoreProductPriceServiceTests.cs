using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using ErrorOr;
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

public class StoreProductPriceServiceTests : IClassFixture<PostgreSqlDatabaseFixture<StoreProductPriceServiceTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoreProductPriceServiceTests> _fixture;

    public StoreProductPriceServiceTests(PostgreSqlDatabaseFixture<StoreProductPriceServiceTests> fixture)
    {
        _fixture = fixture;
    }

    private static (Category Category, Store Store, Product Product) CreateStoreProduct(PosDbContext context)
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        var store = new Store(Guid.NewGuid(), "Test Store", "", null, null, null, null, null, null, "test", DateTime.UtcNow);
        var product = new Product(Guid.NewGuid(), "", "Test Product", null, UnitType.Unit, 0m, category.Id, DateTime.UtcNow, true);
        product.AssignOwner(store.Id);
        context.Categories.Add(category);
        context.Stores.Add(store);
        context.Products.Add(product);
        return (category, store, product);
    }

    private static StoreProductPriceService CreatePriceService(PosDbContext context)
        => new(
            new StoreProductPriceRepository(context),
            new StoreRepository(context),
            new ProductRepository(context, TestCache.Instance),
            new StoreProductRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            new StoreProductPriceResolver(context, TestCache.Instance),
            new StockVersionService(TestCache.Instance));

    private static User CreateUser(Guid userId, Guid storeId)
        => new()
        {
            Id = userId,
            Username = $"priceowner_{userId:N}",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Price Owner",
            Role = UserRole.Manager,
            StoreId = storeId,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

    [Fact]
    public async Task GetPriceAsync_WithStorePrice_ReturnsStorePrice()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
    public async Task GetPriceAsync_WithoutStorePrice_ReturnsZero()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var price = await resolver.GetPriceAsync(product.Id, store.Id);

        Assert.Equal(0m, price);
    }

    [Fact]
    public async Task GetPricesAsync_WithoutStore_ReturnsZeros()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
        var prices = await resolver.GetPricesAsync([product.Id, Guid.NewGuid()], null);

        // Unscoped requests are not supported (task-define-price-resolver-semantics-for-unscoped-requests):
        // every product maps to 0 even though a price exists at some store.
        Assert.Equal(2, prices.Count);
        Assert.All(prices.Values, price => Assert.Equal(0m, price));
    }

    [Fact]
    public async Task GetPriceAsync_WithoutStore_ReturnsZero()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Test Category" };
        var product = new Product(Guid.NewGuid(), "", "Test Product", null, UnitType.Unit, 0m, category.Id, DateTime.UtcNow, true);
        context.Categories.Add(category);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var price = await resolver.GetPriceAsync(product.Id, null);

        Assert.Equal(0m, price);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_CreatesPriceAndHistory()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = true,
            AddedAt = DateTime.UtcNow
        });
        var userId = Guid.NewGuid();
        context.Users.Add(CreateUser(userId, store.Id));
        await context.SaveChangesAsync();

        var storeProductPriceRepo = new StoreProductPriceRepository(context);
        var storeRepo = new StoreRepository(context);
        var productRepo = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo = new StoreProductRepository(context);
        var userRepo = new UserRepository(context);
        var uow = new UnitOfWork(context);
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow, new StoreProductPriceResolver(context, TestCache.Instance), new StockVersionService(TestCache.Instance));
        var result = await service.UpdateStoreProductPriceAsync(store.Id, product.Id, 20.00m, userId);

        Assert.False(result.IsError);
        Assert.Equal(20.00m, result.Value.Price);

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
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow, new StoreProductPriceResolver(context, TestCache.Instance), new StockVersionService(TestCache.Instance));
        var result = await service.UpdateStoreProductPriceAsync(store.Id, product.Id, 25.00m);

        Assert.False(result.IsError);
        Assert.Equal(25.00m, result.Value.Price);

        var history = await context.ProductPriceHistories
            .Where(h => h.StoreId == store.Id && h.ProductId == product.Id)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        Assert.Single(history);
        Assert.Equal(25.00m, history[0].Price);
        Assert.Null(history[0].ChangedByUserId);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_ProductNotLinkedToStore_ReturnsValidationError()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
        await context.SaveChangesAsync();

        var service = CreatePriceService(context);

        var result = await service.UpdateStoreProductPriceAsync(store.Id, product.Id, 20.00m);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.ProductNotLinked", result.FirstError.Code);
        Assert.Equal("Product is not linked to this store.", result.FirstError.Description);
    }

    [Fact]
    public async Task GetPriceHistoryAsync_ReturnsHistoryInDescendingOrder()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
        var service = new StoreProductPriceService(storeProductPriceRepo, storeRepo, productRepo, storeProductRepo, userRepo, uow, new StoreProductPriceResolver(context, TestCache.Instance), new StockVersionService(TestCache.Instance));
        var history = await service.GetPriceHistoryAsync(store.Id, product.Id);

        Assert.Equal(3, history.Count);
        Assert.True(history[0].ChangedAt >= history[1].ChangedAt);
        Assert.True(history[1].ChangedAt >= history[2].ChangedAt);
    }

    [Fact]
    public async Task UpdateStoreProductPriceAsync_InactiveLink_ReturnsValidationError()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product.Id,
            IsActive = false,
            AddedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var service = CreatePriceService(context);

        var result = await service.UpdateStoreProductPriceAsync(store.Id, product.Id, 20.00m);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.ProductNotLinked", result.FirstError.Code);
        Assert.Equal("Product is not linked to this store.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpdateAsync_WithStoreId_UpdatesStorePriceAndLogsHistory()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
        var userId = Guid.NewGuid();
        context.Users.Add(CreateUser(userId, store.Id));
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var productRepo2 = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo2 = new StoreProductRepository(context);
        var inventoryRepo2 = new StoreInventoryRepository(context);
        var priceRepo2 = new StoreProductPriceRepository(context);
        var categoryRepo = new CategoryRepository(context);
        var uow2 = new UnitOfWork(context);
        var service = new ProductService(productRepo2, new ProductImageRepository(context), storeProductRepo2, inventoryRepo2, priceRepo2, categoryRepo, uow2, resolver, new StockVersionService(TestCache.Instance));

        var updated = await service.UpdateAsync(product.Id, new UpdateProductRequest
        {
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = 25.00m,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId
        }, userId, store.Id);

        Assert.NotNull(updated);
        Assert.Equal(25.00m, updated.Price);

        var storePrice = await context.StoreProductPrices
            .FirstOrDefaultAsync(sp => sp.StoreId == store.Id && sp.ProductId == product.Id);
        Assert.NotNull(storePrice);
        Assert.Equal(25.00m, storePrice!.Price);

        var history = await context.ProductPriceHistories
            .Where(h => h.ProductId == product.Id)
            .ToListAsync();

        Assert.Single(history);
        Assert.Equal(25.00m, history[0].Price);
        Assert.Equal(userId, history[0].ChangedByUserId);
    }

    [Fact]
    public async Task UpdateAsync_SamePrice_DoesNotLogHistory()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
            Price = 10.00m,
            UpdatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var resolver = new StoreProductPriceResolver(context, TestCache.Instance);
        var productRepo2 = new ProductRepository(context, TestCache.Instance);
        var storeProductRepo2 = new StoreProductRepository(context);
        var inventoryRepo2 = new StoreInventoryRepository(context);
        var priceRepo2 = new StoreProductPriceRepository(context);
        var categoryRepo = new CategoryRepository(context);
        var uow2 = new UnitOfWork(context);
        var service = new ProductService(productRepo2, new ProductImageRepository(context), storeProductRepo2, inventoryRepo2, priceRepo2, categoryRepo, uow2, resolver, new StockVersionService(TestCache.Instance));

        var updated = await service.UpdateAsync(product.Id, new UpdateProductRequest
        {
            Barcode = product.Barcode,
            Name = "Updated Name",
            Description = product.Description,
            Price = 10.00m,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId
        }, storeId: store.Id);

        Assert.NotNull(updated);
        Assert.Equal("Updated Name", updated.Name);

        var history = await context.ProductPriceHistories
            .Where(h => h.ProductId == product.Id)
            .ToListAsync();

        Assert.Empty(history);
    }

    [Fact]
    public async Task SelectProductsAsync_ReactivateInactiveLink_CreatesPriceAndInventoryRows()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var (_, store, product) = CreateStoreProduct(context);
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
        var service = new StoreProductService(spRepo, invRepo, priceRepo, storeRepo, prodRepo, uow, new StockVersionService(TestCache.Instance));

        var result = await service.SelectProductsAsync(store.Id, new SelectProductsRequest
        {
            ProductIds = [product.Id]
        });

        Assert.False(result.IsError);
        Assert.Single(result.Value);

        var priceRow = await context.StoreProductPrices
            .FirstOrDefaultAsync(sp => sp.StoreId == store.Id && sp.ProductId == product.Id);
        Assert.NotNull(priceRow);
        Assert.Equal(0m, priceRow.Price);

        var inventoryRow = await context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == store.Id && si.ProductId == product.Id);
        Assert.NotNull(inventoryRow);
        Assert.Equal(0, inventoryRow.Stock);
    }
}
