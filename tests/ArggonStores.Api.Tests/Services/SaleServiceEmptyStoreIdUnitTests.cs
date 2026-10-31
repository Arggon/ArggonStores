using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Sales;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Pins #1034 Reviewer L1: SaleService with Guid.Empty (legacy/no-store) must
/// not load inventory at all. Empty inventories → availableStock 0 →
/// InsufficientStockException. Do not "fix" this back into a cross-store read.
/// </summary>
public class SaleServiceEmptyStoreIdUnitTests
{
    private static readonly Guid ProductId = Guid.NewGuid();

    [Fact]
    public async Task CreateSaleAsync_GuidEmptyStore_ThrowsInsufficientStock_AndDoesNotQueryInventory()
    {
        var saleRepository = new Mock<ISaleRepository>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var productRepository = new Mock<IProductRepository>();

        saleRepository
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Sale?)null);

        var product = new Product(
            ProductId,
            "7700000000103",
            "Empty-Store Probe",
            null,
            UnitType.Unit,
            0.21m,
            Guid.NewGuid(),
            DateTime.UtcNow,
            true);
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);

        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        // If anyone reintroduces an unscoped stock load for Guid.Empty, this
        // setup would return rows — the service must never call it.
        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new StoreInventory(Guid.NewGuid(), Guid.NewGuid(), ProductId, 999m, 0, DateTime.UtcNow)
            ]);
        storeInventoryRepository
            .Setup(r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new StoreInventory(Guid.NewGuid(), Guid.NewGuid(), ProductId, 999m, 0, DateTime.UtcNow)
            ]);

        var service = new SaleService(
            saleRepository.Object,
            storeInventoryRepository.Object,
            new Mock<IStockMovementRepository>().Object,
            priceResolver.Object,
            unitOfWork.Object,
            new Mock<IUserRepository>().Object,
            productRepository.Object,
            new Mock<ICashShiftService>().Object,
            new Mock<IStockVersionService>().Object,
            new Mock<IStoreSettingsRepository>().Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);

        var exception = await Assert.ThrowsAsync<InsufficientStockException>(() =>
            service.CreateSaleAsync(
                Guid.Empty,
                new CreateSaleRequest
                {
                    ExternalId = Guid.NewGuid(),
                    PaymentMethod = "card",
                    Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
                },
                cashierId: Guid.NewGuid()));

        Assert.Contains(product.Name, exception.Message);

        storeInventoryRepository.Verify(
            r => r.GetByStoreProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        storeInventoryRepository.Verify(
            r => r.GetStockForProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        saleRepository.Verify(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(
            u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
