using ArggonStores.Api.Controllers;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Products;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Controllers;

public class ProductsCatalogControllerTests
{
    private static ProductsController CreateController(Mock<IProductService> productService)
    {
        var controller = new ProductsController(
            productService.Object,
            new Mock<IStoreProductService>().Object,
            new Mock<IStoreProductPriceService>().Object,
            NullLogger<ProductsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return controller;
    }

    [Fact]
    public async Task GetCatalog_ReturnsPaginatedResponseForAuthenticatedUser()
    {
        var productService = new Mock<IProductService>();
        productService.Setup(s => s.GetCatalogAsync(2, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<ProductCatalogDto>
            {
                Items = new List<ProductCatalogDto>
                {
                    new() { Id = Guid.NewGuid(), Barcode = "111", Name = "Milk", UnitType = "Unit" }
                },
                Page = 2,
                PageSize = 5,
                TotalCount = 12
            });

        var controller = CreateController(productService);

        var actionResult = await controller.GetCatalog(2, 5);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        var response = Assert.IsType<PaginatedResponse<ProductCatalogDto>>(okResult.Value);
        Assert.Equal(2, response.Page);
        Assert.Equal(5, response.PageSize);
        Assert.Equal(12, response.TotalCount);
        Assert.Single(response.Items);
    }

    [Fact]
    public async Task GetCatalog_PassesPagingParameters()
    {
        var productService = new Mock<IProductService>();
        PaginatedResponse<ProductCatalogDto>? captured = null;
        productService.Setup(s => s.GetCatalogAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<ProductCatalogDto>())
            .Callback<int, int, CancellationToken>((p, ps, _) =>
                captured = new PaginatedResponse<ProductCatalogDto> { Page = p, PageSize = ps });

        var controller = CreateController(productService);

        await controller.GetCatalog(3, 50);

        productService.Verify(s => s.GetCatalogAsync(3, 50, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(3, captured!.Page);
        Assert.Equal(50, captured.PageSize);
    }
}
