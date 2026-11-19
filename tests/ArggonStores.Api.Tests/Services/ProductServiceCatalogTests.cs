using ArggonStores.Application.Products;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using Moq;

namespace ArggonStores.Tests.Services;

public class ProductServiceCatalogTests
{
    [Fact]
    public async Task GetCatalogAsync_ReturnsPaginatedResponseFromCachedCatalog()
    {
        var products = new[]
        {
            new Product(Guid.NewGuid(), "111", "Milk", null, UnitType.Unit, 0.1m, Guid.NewGuid(), DateTime.UtcNow),
            new Product(Guid.NewGuid(), "222", "Bread", null, UnitType.Unit, 0.1m, Guid.NewGuid(), DateTime.UtcNow),
            new Product(Guid.NewGuid(), "333", "Eggs", null, UnitType.Unit, 0.1m, Guid.NewGuid(), DateTime.UtcNow)
        };

        var repo = new Mock<IProductRepository>();
        repo.Setup(r => r.GetCatalogPaginatedAsync(2, 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<Product> { products[1], products[2] }, 3));

        var service = CreateService(repo.Object);
        var result = await service.GetCatalogAsync(2, 2);

        Assert.Equal(2, result.Page);
        Assert.Equal(2, result.PageSize);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal("Bread", result.Items[0].Name);
    }

    [Fact]
    public async Task GetCatalogAsync_NormalizesPageAndPageSize()
    {
        var repo = new Mock<IProductRepository>();
        repo.Setup(r => r.GetCatalogPaginatedAsync(1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<Product>(), 0));

        var service = CreateService(repo.Object);
        var result = await service.GetCatalogAsync(0, 0);

        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
    }

    private static ProductService CreateService(IProductRepository productRepository)
    {
        return new ProductService(
            productRepository,
            new Mock<IProductImageRepository>().Object,
            new Mock<IStoreProductRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStoreProductPriceRepository>().Object,
            new Mock<ICategoryRepository>().Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IStoreProductPriceResolver>().Object,
            new Mock<IStockVersionService>().Object);
    }
}
