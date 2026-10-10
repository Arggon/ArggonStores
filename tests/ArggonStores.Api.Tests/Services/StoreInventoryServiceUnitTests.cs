using ArggonStores.Application.Inventory;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Inventory;
using ErrorOr;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Typed-result contract for UpdateInventoryAsync
/// (task-migrate-storescontroller-to-typed-result-errors): every known failure is a
/// coded Error.Validation keeping the endpoint's 400 status and business copy, so
/// the controller maps it via ErrorHttpMapper instead of echoing exception messages.
/// </summary>
public class StoreInventoryServiceUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    private static StoreInventoryService CreateService(
        out Mock<IStoreInventoryRepository> inventoryRepository,
        out Mock<IStoreProductRepository> storeProductRepository,
        out Mock<IStockMovementRepository> stockMovementRepository,
        out Mock<IStoreRepository> storeRepository,
        out Mock<IProductRepository> productRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IStockVersionService> stockVersionService)
    {
        inventoryRepository = new Mock<IStoreInventoryRepository>();
        storeProductRepository = new Mock<IStoreProductRepository>();
        stockMovementRepository = new Mock<IStockMovementRepository>();
        storeRepository = new Mock<IStoreRepository>();
        productRepository = new Mock<IProductRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        stockVersionService = new Mock<IStockVersionService>();

        return new StoreInventoryService(
            inventoryRepository.Object,
            storeProductRepository.Object,
            stockMovementRepository.Object,
            storeRepository.Object,
            productRepository.Object,
            unitOfWork.Object,
            stockVersionService.Object);
    }

    private static Store BuildStore() => new(StoreId, "My Store", "123 Main St", null, null, null, null, null, null, "mystore", DateTime.UtcNow);

    private static Product BuildProduct() => new(ProductId, $"barcode-{ProductId:N}", "Milk", null, UnitType.Unit, 0.21m, Guid.NewGuid(), DateTime.UtcNow);

    private static StoreProduct BuildLink() => new()
    {
        Id = Guid.NewGuid(),
        StoreId = StoreId,
        ProductId = ProductId,
        AddedAt = DateTime.UtcNow,
        IsActive = true
    };

    [Fact]
    public async Task UpdateInventory_StoreNotFound_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out var storeRepository, out _, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        var result = await service.UpdateInventoryAsync(StoreId, ProductId, new UpdateInventoryDto { Stock = 5m, MinStock = 1 });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.NotFound", result.FirstError.Code);
        Assert.Equal("Store not found.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpdateInventory_ProductNotFound_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out var storeRepository, out var productRepository, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());
        productRepository
            .Setup(r => r.GetByIdAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        var result = await service.UpdateInventoryAsync(StoreId, ProductId, new UpdateInventoryDto { Stock = 5m, MinStock = 1 });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Product.NotFound", result.FirstError.Code);
        Assert.Equal("Product not found.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpdateInventory_ProductNotLinked_ReturnsValidationError()
    {
        var service = CreateService(out _, out var storeProductRepository, out _, out var storeRepository, out var productRepository, out _, out _);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());
        productRepository
            .Setup(r => r.GetByIdAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildProduct());
        storeProductRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreProduct?)null);

        var result = await service.UpdateInventoryAsync(StoreId, ProductId, new UpdateInventoryDto { Stock = 5m, MinStock = 1 });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.ProductNotLinked", result.FirstError.Code);
        Assert.Equal("Product is not linked to this store.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpdateInventory_InactiveLink_ReturnsValidationError()
    {
        var service = CreateService(out _, out var storeProductRepository, out _, out var storeRepository, out var productRepository, out _, out _);

        var inactiveLink = BuildLink();
        inactiveLink.IsActive = false;

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());
        productRepository
            .Setup(r => r.GetByIdAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildProduct());
        storeProductRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inactiveLink);

        var result = await service.UpdateInventoryAsync(StoreId, ProductId, new UpdateInventoryDto { Stock = 5m, MinStock = 1 });

        Assert.True(result.IsError);
        Assert.Equal("Store.ProductNotLinked", result.FirstError.Code);
    }

    [Fact]
    public async Task UpdateInventory_NewInventory_CreatesRowMovementAndBumpsVersion()
    {
        var service = CreateService(out var inventoryRepository, out var storeProductRepository, out var stockMovementRepository, out var storeRepository, out var productRepository, out var unitOfWork, out var stockVersionService);

        storeRepository
            .Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildStore());
        productRepository
            .Setup(r => r.GetByIdAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildProduct());
        storeProductRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildLink());
        inventoryRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreInventory?)null);

        var result = await service.UpdateInventoryAsync(StoreId, ProductId, new UpdateInventoryDto { Stock = 5m, MinStock = 1 });

        Assert.False(result.IsError);
        Assert.Equal(ProductId, result.Value.ProductId);
        Assert.Equal("Milk", result.Value.ProductName);
        Assert.Equal(5m, result.Value.Stock);
        Assert.Equal(1, result.Value.MinStock);

        inventoryRepository.Verify(r => r.AddAsync(It.Is<StoreInventory>(si =>
            si.StoreId == StoreId && si.ProductId == ProductId && si.Stock == 5m && si.MinStock == 1), It.IsAny<CancellationToken>()), Times.Once);
        stockMovementRepository.Verify(r => r.AddAsync(It.Is<StockMovement>(m =>
            m.Type == MovementType.Inbound && m.Quantity == 5m), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        stockVersionService.Verify(r => r.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
