using ArggonStores.Api.Controllers;
using ArggonStores.Application.Marketplace;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Controllers;

public class MarketplaceSearchControllerTests
{
    private static MarketplaceController CreateController(Mock<IMarketplaceSearchService> searchService)
    {
        var controller = new MarketplaceController(searchService.Object, NullLogger<MarketplaceController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return controller;
    }

    [Fact]
    public async Task Search_ReturnsPaginatedResponse()
    {
        var searchService = new Mock<IMarketplaceSearchService>();
        searchService.Setup(s => s.SearchProductsAsync("milk", null, null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResponse<SearchResult>
            {
                Items = new List<SearchResult>
                {
                    new() { ProductId = Guid.NewGuid(), ProductName = "Fresh Milk 1L", Price = 1.5m, UnitType = "Unit" }
                },
                Page = 1,
                PageSize = 20,
                TotalCount = 25
            });

        var controller = CreateController(searchService);
        var actionResult = await controller.Search("milk", null, null, 1, 20);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        var response = Assert.IsType<PaginatedResponse<SearchResult>>(okResult.Value);
        Assert.Equal(1, response.Page);
        Assert.Equal(20, response.PageSize);
        Assert.Equal(25, response.TotalCount);
        Assert.Single(response.Items);
    }

    [Fact]
    public async Task Search_WithNoQuery_ReturnsBadRequest()
    {
        var controller = CreateController(new Mock<IMarketplaceSearchService>());
        var actionResult = await controller.Search(null, null, null, 1, 20);

        Assert.IsType<BadRequestObjectResult>(actionResult.Result);
    }
}
