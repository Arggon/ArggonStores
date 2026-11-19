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

        // These tests pin availability/paging; image mapping is covered by the API
        // integration tests, so the image repository simply reports no images.
        var productImageRepository = new Mock<IProductImageRepository>();
        productImageRepository
            .Setup(r => r.GetReferencesByProductIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        return new StorefrontProductService(
            storefrontRepository.Object,
            priceResolver.Object,
            inventoryRepository.Object,
            productImageRepository.Object);
    }

    private static Product BuildProduct(Guid id, string name, string barcode, Guid? categoryId = null, bool isActive = true)
    {
        return new Product(id, barcode, name, null, UnitType.Unit, 0.21m, categoryId ?? CategoryId, DateTime.UtcNow, isActive);
    }

    private static StoreInventory BuildInventory(Guid productId, Guid storeId, decimal stock)
    {
        return new StoreInventory(Guid.NewGuid(), storeId, productId, stock, 0, DateTime.UtcNow);
    }

    private static void SetupServerSide(
        Mock<IStorefrontProductRepository> storefrontRepository,
        List<Product> items,
        int totalCount)
    {
        storefrontRepository
            .Setup(r => r.GetActiveWithStockAsync(
                It.IsAny<Guid?>(),
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string?>(),
                It.IsAny<Guid?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((items, totalCount));
    }

    // ── GetProductsAsync: availability & scoping ─────────────────────

    [Fact]
    public async Task GetProducts_StoreScoped_DoesNotFilterAfterPaging_RepositoryOwnsPriceFilter()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var inStock = BuildProduct(ProductId, "Milk", "123456");
        var priced = BuildProduct(OtherProductId, "Bread", "654321");

        // The repository owns the priceable filter (bug-pagination-underfills-
        // pages-with-price-filter): it returns only priceable, in-stock items and
        // a TotalCount that matches. The service must pass the page through
        // unfiltered so pages stay full and counts stay consistent.
        SetupServerSide(storefrontRepository, [inStock, priced], 2);

        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(OtherProductId, StoreId, 3m)
            ]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal>
            {
                [ProductId] = 10m,
                [OtherProductId] = 4m
            });

        var result = await service.GetProductsAsync(null, 1, 10, null, StoreId);

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(ProductId, result.Items[0].Id);
        Assert.Equal(10m, result.Items[0].Price);
        Assert.Equal(5m, result.Items[0].AvailableStock);
        Assert.True(result.Items[0].InStock);
    }

    [Fact]
    public async Task GetProducts_TotalCountMatchesItemPages_WhenRepositoryFiltersPriceables()
    {
        // Page fullness invariant: a page of pageSize must carry pageSize items
        // whenever the repo reports more, and TotalCount counts priceable
        // products only — the service must never drop items post-paging.
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var alpha = BuildProduct(Guid.NewGuid(), "Alpha", "100");
        var bravo = BuildProduct(Guid.NewGuid(), "Bravo", "200");
        SetupServerSide(storefrontRepository, [alpha, bravo], 5);

        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([BuildInventory(alpha.Id, StoreId, 5m), BuildInventory(bravo.Id, StoreId, 5m)]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [alpha.Id] = 5m, [bravo.Id] = 5m });

        var result = await service.GetProductsAsync(null, 1, 2, null, StoreId);

        Assert.Equal(2, result.Items.Count);
        Assert.Equal(5, result.TotalCount);
    }

    [Fact]
    public async Task GetProducts_WithoutStore_DoesNotLoadStock()
    {
        // #1034: no storeId → no inventory round-trip (defense in depth; HTTP always passes store).
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        SetupServerSide(storefrontRepository, [product], 1);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 8.50m });

        var result = await service.GetProductsAsync(null, 1, 10, null, null);

        var item = Assert.Single(result.Items);
        Assert.Equal(0m, item.AvailableStock);
        Assert.False(item.InStock);
        inventoryRepository.Verify(
            r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetProducts_OutOfStockProduct_IsExcluded()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        // The repository query excludes out-of-stock products server-side.
        SetupServerSide(storefrontRepository, new List<Product>(), 0);
        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal>());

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
        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                BuildInventory(ProductId, StoreId, 5m),
                BuildInventory(OtherProductId, StoreId, 5m)
            ]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m, [OtherProductId] = 5m });

        // Search/filtering is pushed to the DB, which returns only the matching page.
        SetupServerSide(storefrontRepository, [milk], 1);
        var byName = await service.GetProductsAsync("mil", 1, 10, null, StoreId);
        Assert.Single(byName.Items);
        Assert.Equal("Milk", byName.Items[0].Name);

        SetupServerSide(storefrontRepository, [bread], 1);
        var byBarcode = await service.GetProductsAsync("654321", 1, 10, null, StoreId);
        Assert.Single(byBarcode.Items);
        Assert.Equal("Bread", byBarcode.Items[0].Name);
    }

    [Fact]
    public async Task GetProducts_CategoryFilter_ReturnsOnlyMatchingProducts()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var milk = BuildProduct(ProductId, "Milk", "123456", CategoryId);
        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([BuildInventory(ProductId, StoreId, 5m)]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        // Category filtering is pushed to the DB.
        SetupServerSide(storefrontRepository, [milk], 1);
        var result = await service.GetProductsAsync(null, 1, 10, CategoryId, StoreId);

        var item = Assert.Single(result.Items);
        Assert.Equal(ProductId, item.Id);
    }

    [Fact]
    public async Task GetProducts_Pagination_ReflectsServerSidePages()
    {
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var alpha = BuildProduct(Guid.NewGuid(), "Alpha", "100");
        var bravo = BuildProduct(Guid.NewGuid(), "Bravo", "200");
        var charlie = BuildProduct(Guid.NewGuid(), "Charlie", "300");

        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { alpha, bravo, charlie }.Select(p => BuildInventory(p.Id, StoreId, 5m)).ToList());
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<IEnumerable<Guid>>(), StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [alpha.Id] = 5m, [bravo.Id] = 5m, [charlie.Id] = 5m });

        // Page 1: repo returns the first page ordered by name, page 2 returns the remainder.
        SetupServerSide(storefrontRepository, [alpha, bravo], 3);
        var firstPage = await service.GetProductsAsync(null, 1, 2, null, StoreId);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(["Alpha", "Bravo"], firstPage.Items.Select(i => i.Name));

        SetupServerSide(storefrontRepository, [charlie], 3);
        var secondPage = await service.GetProductsAsync(null, 2, 2, null, StoreId);
        Assert.Single(secondPage.Items);
        Assert.Equal("Charlie", secondPage.Items[0].Name);
    }

    // ── GetProductByIdAsync ──────────────────────────────────────────

    private static void SetupInventoryForProduct(Mock<IStoreInventoryRepository> inventoryRepository, List<StoreInventory> inventories)
    {
        inventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(inventories);
    }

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
        SetupInventoryForProduct(inventoryRepository, [BuildInventory(ProductId, StoreId, 5m)]);
        priceResolver
            .Setup(r => r.GetPriceAsync(ProductId, StoreId, It.IsAny<CancellationToken>()))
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
        SetupInventoryForProduct(inventoryRepository,
        [
            BuildInventory(ProductId, StoreId, 5m),
            BuildInventory(ProductId, OtherStoreId, 20m)
        ]);
        priceResolver
            .Setup(r => r.GetPriceAsync(ProductId, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(10m);

        var result = await service.GetProductByIdAsync(ProductId, StoreId);

        Assert.NotNull(result);
        Assert.Equal(5m, result.AvailableStock);
        Assert.True(result.InStock);
        Assert.Equal(10m, result.Price);
    }

    [Fact]
    public async Task GetProductById_WithoutStore_DoesNotLoadStock()
    {
        // #1034: no storeId → AvailableStock 0; repository not called.
        var service = CreateService(out var storefrontRepository, out var priceResolver, out var inventoryRepository);

        var product = BuildProduct(ProductId, "Milk", "123456");
        storefrontRepository
            .Setup(r => r.GetByIdWithStockAsync(ProductId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        priceResolver
            .Setup(r => r.GetPriceAsync(ProductId, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(10m);

        var result = await service.GetProductByIdAsync(ProductId, null);

        Assert.NotNull(result);
        Assert.Equal(0m, result.AvailableStock);
        Assert.False(result.InStock);
        inventoryRepository.Verify(
            r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
