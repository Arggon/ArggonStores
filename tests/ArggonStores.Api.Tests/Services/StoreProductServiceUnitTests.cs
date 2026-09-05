using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Moq;

namespace ArggonStores.Tests.Services;

public class StoreProductServiceUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid OtherStoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private static readonly Guid OtherProductId = Guid.NewGuid();

    private static StoreProductService CreateService(
        out Mock<IStoreProductRepository> storeProductRepository,
        out Mock<IStoreInventoryRepository> inventoryRepository,
        out Mock<IStoreProductPriceRepository> priceRepository,
        out Mock<IStoreRepository> storeRepository,
        out Mock<IProductRepository> productRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IStockVersionService> stockVersionService)
    {
        storeProductRepository = new Mock<IStoreProductRepository>();
        inventoryRepository = new Mock<IStoreInventoryRepository>();
        priceRepository = new Mock<IStoreProductPriceRepository>();
        storeRepository = new Mock<IStoreRepository>();
        productRepository = new Mock<IProductRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        stockVersionService = new Mock<IStockVersionService>();

        return new StoreProductService(
            storeProductRepository.Object,
            inventoryRepository.Object,
            priceRepository.Object,
            storeRepository.Object,
            productRepository.Object,
            unitOfWork.Object,
            stockVersionService.Object);
    }

    private static Store BuildStore() => new(StoreId, "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);

    private static Product BuildProduct(Guid id, string name = "Milk")
    {
        return new Product(id, $"barcode-{id:N}", name, null, UnitType.Unit, 0.21m, Guid.NewGuid(), DateTime.UtcNow);
    }

    private static StoreProduct BuildLink(Guid productId, Guid? storeId = null, bool isActive = true)
    {
        return new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = storeId ?? StoreId,
            ProductId = productId,
            AddedAt = DateTime.UtcNow,
            IsActive = isActive
        };
    }

    private static void SetupStoreAndProducts(
        Mock<IStoreRepository> storeRepository,
        Mock<IProductRepository> productRepository,
        List<Product> products)
    {
        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((List<Guid> ids, CancellationToken _) => products.Where(p => ids.Contains(p.Id)).ToList());
    }

    private static void SetupGetProductsPath(
        Mock<IStoreProductRepository> storeProductRepository,
        Product product,
        decimal price)
    {
        storeProductRepository
            .Setup(r => r.GetActiveProductIdsAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([product.Id]);
    }

    // ── SelectProductsAsync: validation ──────────────────────────────

    [Fact]
    public async Task SelectProducts_StoreNotFound_Throws()
    {
        var service = CreateService(out _, out _, out _, out var storeRepository, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.SelectProductsAsync(StoreId, new SelectProductsRequest { ProductIds = [ProductId] }));
        Assert.Equal("Store not found.", ex.Message);
    }

    [Fact]
    public async Task SelectProducts_NoProductIds_Throws()
    {
        var service = CreateService(out _, out _, out _, out var storeRepository, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.SelectProductsAsync(StoreId, new SelectProductsRequest { ProductIds = [] }));
        Assert.Equal("At least one product must be selected.", ex.Message);
    }

    [Fact]
    public async Task SelectProducts_InvalidProductIds_Throws()
    {
        var service = CreateService(out _, out _, out _, out var storeRepository, out var productRepository, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((List<Guid> ids, CancellationToken _) => ids.Contains(ProductId) ? [BuildProduct(ProductId)] : []);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.SelectProductsAsync(StoreId, new SelectProductsRequest { ProductIds = [ProductId, OtherProductId] }));
        Assert.Equal($"Products not found: {OtherProductId}", ex.Message);
    }

    // ── SelectProductsAsync: linking new products ────────────────────

    [Fact]
    public async Task SelectProducts_NewProduct_CreatesLinkInventoryAndPrice()
    {
        var service = CreateService(out var storeProductRepository, out var inventoryRepository, out var priceRepository, out var storeRepository, out var productRepository, out var unitOfWork, out _);

        var product = BuildProduct(ProductId);
        SetupStoreAndProducts(storeRepository, productRepository, [product]);
        SetupGetProductsPath(storeProductRepository, product, 9.99m);

        storeProductRepository
            .Setup(r => r.GetByStoreAndProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        storeProductRepository
            .Setup(r => r.AddAsync(It.IsAny<StoreProduct>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        inventoryRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreInventory?)null);
        inventoryRepository
            .Setup(r => r.AddAsync(It.IsAny<StoreInventory>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        priceRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreProductPrice?)null);
        priceRepository
            .Setup(r => r.AddAsync(It.IsAny<StoreProductPrice>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        priceRepository
            .Setup(r => r.GetPricesForProductsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreProductPrice { ProductId = ProductId, Price = 9.99m }]);

        var result = await service.SelectProductsAsync(StoreId, new SelectProductsRequest { ProductIds = [ProductId] });

        Assert.Single(result);
        Assert.Equal(ProductId, result[0].Id);
        Assert.Equal(9.99m, result[0].Price);

        storeProductRepository.Verify(r => r.AddAsync(It.Is<StoreProduct>(sp =>
            sp.StoreId == StoreId && sp.ProductId == ProductId && sp.IsActive), It.IsAny<CancellationToken>()), Times.Once);
        inventoryRepository.Verify(r => r.AddAsync(It.Is<StoreInventory>(si =>
            si.StoreId == StoreId && si.ProductId == ProductId && si.Stock == 0m), It.IsAny<CancellationToken>()), Times.Once);
        priceRepository.Verify(r => r.AddAsync(It.Is<StoreProductPrice>(p =>
            p.StoreId == StoreId && p.ProductId == ProductId && p.Price == 0m), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SelectProducts_ExistingActiveLink_DoesNotDuplicateLinkOrData()
    {
        var service = CreateService(out var storeProductRepository, out var inventoryRepository, out var priceRepository, out var storeRepository, out var productRepository, out var unitOfWork, out _);

        var product = BuildProduct(ProductId);
        SetupStoreAndProducts(storeRepository, productRepository, [product]);
        SetupGetProductsPath(storeProductRepository, product, 5m);

        var links = new List<StoreProduct> { BuildLink(ProductId) };
        storeProductRepository
            .Setup(r => r.GetByStoreAndProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => links);

        priceRepository
            .Setup(r => r.GetPricesForProductsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreProductPrice { ProductId = ProductId, Price = 5m }]);

        var result = await service.SelectProductsAsync(StoreId, new SelectProductsRequest { ProductIds = [ProductId] });

        Assert.Single(result);
        Assert.Equal(5m, result[0].Price);

        storeProductRepository.Verify(r => r.AddAsync(It.IsAny<StoreProduct>(), It.IsAny<CancellationToken>()), Times.Never);
        inventoryRepository.Verify(r => r.AddAsync(It.IsAny<StoreInventory>(), It.IsAny<CancellationToken>()), Times.Never);
        priceRepository.Verify(r => r.AddAsync(It.IsAny<StoreProductPrice>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SelectProducts_ExistingInactiveLink_ReactivatesAndBackfillsMissingData()
    {
        var service = CreateService(out var storeProductRepository, out var inventoryRepository, out var priceRepository, out var storeRepository, out var productRepository, out _, out _);

        var product = BuildProduct(ProductId);
        SetupStoreAndProducts(storeRepository, productRepository, [product]);
        SetupGetProductsPath(storeProductRepository, product, 3m);

        var inactiveLink = BuildLink(ProductId, isActive: false);
        var links = new List<StoreProduct> { inactiveLink };
        storeProductRepository
            .Setup(r => r.GetByStoreAndProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => links);

        inventoryRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreInventory?)null);
        inventoryRepository
            .Setup(r => r.AddAsync(It.IsAny<StoreInventory>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        priceRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreProductPrice?)null);
        priceRepository
            .Setup(r => r.AddAsync(It.IsAny<StoreProductPrice>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        priceRepository
            .Setup(r => r.GetPricesForProductsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreProductPrice { ProductId = ProductId, Price = 3m }]);

        var result = await service.SelectProductsAsync(StoreId, new SelectProductsRequest { ProductIds = [ProductId] });

        Assert.Single(result);
        Assert.True(inactiveLink.IsActive);
        storeProductRepository.Verify(r => r.Update(inactiveLink), Times.Once);
        storeProductRepository.Verify(r => r.AddAsync(It.IsAny<StoreProduct>(), It.IsAny<CancellationToken>()), Times.Never);
        inventoryRepository.Verify(r => r.AddAsync(It.IsAny<StoreInventory>(), It.IsAny<CancellationToken>()), Times.Once);
        priceRepository.Verify(r => r.AddAsync(It.IsAny<StoreProductPrice>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── GetProductsAsync ─────────────────────────────────────────────

    [Fact]
    public async Task GetProducts_StoreNotFound_Throws()
    {
        var service = CreateService(out _, out _, out _, out var storeRepository, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.GetProductsAsync(StoreId));
        Assert.Equal("Store not found.", ex.Message);
    }

    [Fact]
    public async Task GetProducts_ReturnsOnlyActiveLinksForStore_WithResolvedPrices()
    {
        var service = CreateService(out var storeProductRepository, out _, out var priceRepository, out var storeRepository, out var productRepository, out _, out _);

        var activeProduct = BuildProduct(ProductId, "Milk");
        SetupStoreAndProducts(storeRepository, productRepository, [activeProduct]);

        storeProductRepository
            .Setup(r => r.GetActiveProductIdsAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([ProductId]);

        priceRepository
            .Setup(r => r.GetPricesForProductsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreProductPrice { ProductId = ProductId, Price = 7.50m }]);

        var result = await service.GetProductsAsync(StoreId);

        var item = Assert.Single(result);
        Assert.Equal(ProductId, item.Id);
        Assert.Equal("Milk", item.Name);
        Assert.Equal(7.50m, item.Price);
        Assert.Equal("Unit", item.UnitType);
    }

    // ── RemoveProductAsync ───────────────────────────────────────────

    [Fact]
    public async Task RemoveProduct_NoLink_ReturnsFalse()
    {
        var service = CreateService(out var storeProductRepository, out _, out _, out _, out _, out _, out _);

        storeProductRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreProduct?)null);

        Assert.False(await service.RemoveProductAsync(StoreId, ProductId));
    }

    [Fact]
    public async Task RemoveProduct_ExistingLink_DeactivatesAndReturnsTrue()
    {
        var service = CreateService(out var storeProductRepository, out _, out _, out _, out _, out var unitOfWork, out _);

        var link = BuildLink(ProductId);
        storeProductRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(link);

        var result = await service.RemoveProductAsync(StoreId, ProductId);

        Assert.True(result);
        Assert.False(link.IsActive);
        storeProductRepository.Verify(r => r.Update(link), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
