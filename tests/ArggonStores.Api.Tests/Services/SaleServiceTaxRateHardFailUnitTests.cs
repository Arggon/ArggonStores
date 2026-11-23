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









public class SaleServiceTaxRateHardFailUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    [Theory]
    [InlineData(10)]
    [InlineData(1.01)]
    [InlineData(-0.5)]
    public async Task CreateSaleAsync_ProductWithOutOfRangeTaxRate_ThrowsActionableErrorAndPersistsNothing(decimal legacyRate)
    {
        var (service, saleRepository, unitOfWork, product) = MakeSaleService();
        SetLegacyTaxRate(product, legacyRate);

        var exception = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.CreateSaleAsync(
                StoreId,
                new CreateSaleRequest
                {
                    ExternalId = Guid.NewGuid(),
                    PaymentMethod = "card",
                    Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
                },
                cashierId: Guid.NewGuid()));



        Assert.Contains(product.Name, exception.Message);
        Assert.Contains("Inventory", exception.Message);



        saleRepository.Verify(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CreateSaleAsync_BoundaryTaxRates_StillSellAndComputeFromTheRate(decimal boundaryRate)
    {
        var (service, saleRepository, _, product) = MakeSaleService();
        SetLegacyTaxRate(product, boundaryRate);

        var result = await service.CreateSaleAsync(
            StoreId,
            new CreateSaleRequest
            {
                ExternalId = Guid.NewGuid(),
                PaymentMethod = "card",
                Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
            },
            cashierId: Guid.NewGuid());

        Assert.True(result!.Created);
        var line = Assert.Single(result.Sale.Items);
        Assert.Equal(boundaryRate, line.TaxRate);

        Assert.Equal(10m * boundaryRate, result.Sale.TaxTotal);
        Assert.Equal(10m + 10m * boundaryRate, result.Sale.Total);
        saleRepository.Verify(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1.01)]
    [InlineData(-0.5)]
    public async Task CreateSaleFromOrderAsync_OrderItemWithLegacyOutOfRangeTaxRate_ThrowsActionableErrorAndPersistsNothing(decimal legacyRate)
    {
        var (service, saleRepository, unitOfWork, product) = MakeSaleService();
        var order = MakeOrder(legacyRate);





        var exception = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.CreateSaleFromOrderAsync(order, processedByUserId: null, stockMovementAlreadyRecorded: false));


        Assert.Contains(product.Name, exception.Message);
        Assert.Contains("Inventory", exception.Message);




        saleRepository.Verify(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CreateSaleFromOrderAsync_BoundaryTaxRates_StillConvertToASale(decimal boundaryRate)
    {
        var (service, saleRepository, _, _) = MakeSaleService();
        var order = MakeOrder(boundaryRate);

        var response = await service.CreateSaleFromOrderAsync(order, processedByUserId: null, stockMovementAlreadyRecorded: false);

        var line = Assert.Single(response.Items);
        Assert.Equal(ProductId, line.ProductId);
        Assert.Equal(boundaryRate, line.TaxRate);
        Assert.Equal(10m + 10m * boundaryRate, response.Total);
        saleRepository.Verify(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()), Times.Once);
    }





    private static EcommerceOrder MakeOrder(decimal taxRate) =>
        new(
            Guid.NewGuid(),
            StoreId,
            Guid.NewGuid(),
            "order-token-legacy-rate",
            "Guest Customer",
            "guest@example.com",
            null,
            FulfillmentMethod.Pickup,
            null,
            null,
            null,
            null,
            null,
            null,
            10m,
            10m * taxRate,
            10m + 10m * taxRate,
            DateTime.UtcNow,
            EcommerceOrderStatus.PendingPayment)
        {
            Items =
            [
                new EcommerceOrderItem(
                    Guid.NewGuid(),
                    ProductId,
                    "Legacy Rate Product",
                    "7700000000004",
                    10m,
                    1m,
                    taxRate,
                    10m,
                    10m * taxRate,
                    10m + 10m * taxRate)
            ]
        };

    private static (SaleService Service, Mock<ISaleRepository> SaleRepository, Mock<IUnitOfWork> UnitOfWork, Product Product) MakeSaleService()
    {
        var saleRepository = new Mock<ISaleRepository>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var productRepository = new Mock<IProductRepository>();

        Sale? storedSale = null;
        saleRepository
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Sale?)null);
        saleRepository
            .Setup(r => r.GetDailyReceiptCountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        saleRepository
            .Setup(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
            .Callback<Sale, CancellationToken>((sale, _) => storedSale = sale)
            .Returns(Task.CompletedTask);
        saleRepository
            .Setup(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => storedSale);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken _) => operation(_));

        var product = new Product(ProductId, "7700000000004", "Legacy Rate Product", null, UnitType.Unit, 0.21m, Guid.NewGuid(), DateTime.UtcNow, true);
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);

        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 5, DateTime.UtcNow)]);
        storeInventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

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

        return (service, saleRepository, unitOfWork, product);
    }




    private static void SetLegacyTaxRate(Product product, decimal rate) =>
        typeof(Product).GetProperty(nameof(Product.TaxRate))!.SetValue(product, rate);
}
