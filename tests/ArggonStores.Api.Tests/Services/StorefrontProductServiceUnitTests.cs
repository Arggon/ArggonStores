using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Moq;

namespace ArggonStores.Tests.Services;

public class StorefrontProductServiceUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid OtherStoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private static readonly Guid OtherProductId = Guid.NewGuid();
    private static readonly Guid CategoryId = Guid.NewGuid();

    private static StorefrontProductService CreateService(
        out Mock<IStorefrontProductRepository> storefrontRepository,
        out Mock<IStoreProductPriceResolver> priceResolver,
        out Mock<IStoreInventoryRepository> inventoryRepository)
    {
        storefrontRepository = new Mock<IStorefrontProductRepository>();
        priceResolver = new Mock<IStoreProductPriceResolver>();
        inventoryRepository = new Mock<IStoreInventoryRepository>();

        return new StorefrontProductService(
            storefrontRepository.Object,
            priceResolver.Object,
            inventoryRepository.Object);
    }

    private static Product BuildProduct(Guid id, string name, string barcode, Guid? categoryId = null, bool isActive = true)
    {
        return new Product(id, barcode, name, null, UnitType.Unit, 0.21m, categoryId ?? CategoryId, DateTime.UtcNow, isActive);
    }

    private static StoreInventory BuildInventory(Guid productId, Guid storeId, decimal stock)
    {
        return new StoreInventory(Guid.NewGuid(), storeId, productId, stock, 0, DateTime.UtcNow);
    }

    // ── GetProductsAsync: availability & scoping ─────────────────────

    [Fact]
    public async Task GetProducts_StoreScoped_ReturnsOnlyInStockProductsWithPositivePrice()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var inStock = BuildProduct(ProductId, "Milk", "123456");
        var noPrice = BuildProduct(OtherProductId, "Bread", "654321");
        var otherStore = BuildProduct(Guid.NewGuid(), "Eggs", "111111");

        storefrontRepository
            .Setup(r => r.GetActiveByStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([inStock, noPrice, otherStore]);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(OtherProductId, StoreId, 3m),
                BuildInventory(otherStore.Id, OtherStoreId, 9m)
            ]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId))
            .ReturnsAsync(new Dictionary<Guid, decimal>
            {
                [ProductId] = 10m,
                [OtherProductId] = 0m,
                [otherStore.Id] = 12m
            });

        var result = await service.GetProductsAsync(null, 1, 10, null, StoreId);

        var item = Assert.Single(result.Items);
        Assert.Equal(ProductId, item.Id);
        Assert.Equal(10m, item.Price);
        Assert.Equal(5m, item.AvailableStock);
        Assert.True(item.InStock);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task GetProducts_WithoutStore_AggregatesStockAcrossStores()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        storefrontRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(ProductId, OtherStoreId, 3m)
            ]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<Guid?>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 8.50m });

        var result = await service.GetProductsAsync(null, 1, 10, null, null);

        var item = Assert.Single(result.Items);
        Assert.Equal(8m, item.AvailableStock);
        Assert.True(item.InStock);
    }

    [Fact]
    public async Task GetProducts_OutOfStockProduct_IsExcluded()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        storefrontRepository
            .Setup(r => r.GetActiveByStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([BuildInventory(ProductId, StoreId, 0m)]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        var result = await service.GetProductsAsync(null, 1, 10, null, StoreId);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
    }

    // ── GetProductsAsync: search & category filters ──────────────────

    [Fact]
    public async Task GetProducts_SearchFiltersByNameAndBarcode()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var milk = BuildProduct(ProductId, "Milk", "123456");
        var bread = BuildProduct(OtherProductId, "Bread", "654321");
        storefrontRepository
            .Setup(r => r.GetActiveByStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([milk, bread]);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(OtherProductId, StoreId, 5m)
            ]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m, [OtherProductId] = 5m });

        var byName = await service.GetProductsAsync("mil", 1, 10, null, StoreId);
        Assert.Single(byName.Items);
        Assert.Equal("Milk", byName.Items[0].Name);

        var byBarcode = await service.GetProductsAsync("654321", 1, 10, null, StoreId);
        Assert.Single(byBarcode.Items);
        Assert.Equal("Bread", byBarcode.Items[0].Name);
    }

    [Fact]
    public async Task GetProducts_CategoryFilter_ReturnsOnlyMatchingProducts()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var milk = BuildProduct(ProductId, "Milk", "123456", CategoryId);
        var bread = BuildProduct(OtherProductId, "Bread", "654321", Guid.NewGuid());
        storefrontRepository
            .Setup(r => r.GetActiveByStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([milk, bread]);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(OtherProductId, StoreId, 5m)
            ]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m, [OtherProductId] = 5m });

        var result = await service.GetProductsAsync(null, 1, 10, CategoryId, StoreId);

        var item = Assert.Single(result.Items);
        Assert.Equal(ProductId, item.Id);
    }

    [Fact]
    public async Task GetProducts_Pagination_PagesFilteredResults()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var products = new[]
        {
            BuildProduct(Guid.NewGuid(), "Alpha", "100"),
            BuildProduct(Guid.NewGuid(), "Bravo", "200"),
            BuildProduct(Guid.NewGuid(), "Charlie", "300")
        };
        storefrontRepository
            .Setup(r => r.GetActiveByStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(products.ToList());
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(products.Select(p => BuildInventory(p.Id, StoreId, 5m)).ToList());
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId))
            .ReturnsAsync(products.ToDictionary(p => p.Id, _ => 5m));

        var firstPage = await service.GetProductsAsync(null, 1, 2, null, StoreId);
        var secondPage = await service.GetProductsAsync(null, 2, 2, null, StoreId);

        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(["Alpha", "Bravo"], firstPage.Items.Select(i => i.Name));
        Assert.Single(secondPage.Items);
        Assert.Equal("Charlie", secondPage.Items[0].Name);
    }

    // ── GetProductByIdAsync ──────────────────────────────────────────

    [Fact]
    public async Task GetProductById_ProductMissing_ReturnsNull()
    {
        var service = CreateService(out var storefrontRepository, out _, out _);

        storefrontRepository
            .Setup(r => r.GetByIdWithStockAsync(ProductId, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        Assert.Null(await service.GetProductByIdAsync(ProductId, StoreId));
    }

    [Fact]
    public async Task GetProductById_InactiveProduct_ReturnsNull()
    {
        var service = CreateService(out var storefrontRepository, out _, out _);

        var product = BuildProduct(ProductId, "Milk", "123456", isActive: false);
        storefrontRepository
            .Setup(r => r.GetByIdWithStockAsync(ProductId, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);

        Assert.Null(await service.GetProductByIdAsync(ProductId, StoreId));
    }

    [Fact]
    public async Task GetProductById_NoConfiguredPrice_ReturnsNull()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        storefrontRepository
            .Setup(r => r.GetByIdWithStockAsync(ProductId, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([BuildInventory(ProductId, StoreId, 5m)]);
        priceResolver
            .Setup(r => r.GetPriceAsync(ProductId, StoreId))
            .ReturnsAsync(0m);

        Assert.Null(await service.GetProductByIdAsync(ProductId, StoreId));
    }

    [Fact]
    public async Task GetProductById_StoreScoped_StockIsLimitedToStore()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        storefrontRepository
            .Setup(r => r.GetByIdWithStockAsync(ProductId, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(ProductId, OtherStoreId, 20m)
            ]);
        priceResolver
            .Setup(r => r.GetPriceAsync(ProductId, StoreId))
            .ReturnsAsync(10m);

        var result = await service.GetProductByIdAsync(ProductId, StoreId);

        Assert.NotNull(result);
        Assert.Equal(5m, result.AvailableStock);
        Assert.True(result.InStock);
        Assert.Equal(10m, result.Price);
    }

    [Fact]
    public async Task GetProductById_WithoutStore_StockIsAggregated()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        storefrontRepository
            .Setup(r => r.GetByIdWithStockAsync(ProductId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        inventoryRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(ProductId, OtherStoreId, 3m)
            ]);
        priceResolver
            .Setup(r => r.GetPriceAsync(ProductId, It.IsAny<Guid?>()))
            .ReturnsAsync(10m);

        var result = await service.GetProductByIdAsync(ProductId, null);

        Assert.NotNull(result);
        Assert.Equal(8m, result.AvailableStock);
        Assert.True(result.InStock);
    }
}
