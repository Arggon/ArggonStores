using ArggonStores.Application.Marketplace;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/marketplace")]
[Authorize]
public class MarketplaceController : ControllerBase
{
    private readonly IMarketplaceSearchService _searchService;

    public MarketplaceController(IMarketplaceSearchService searchService)
    {
        _searchService = searchService;
    }

    [HttpGet("search")]
    [AllowAnonymous]
    public async Task<ActionResult<PaginatedResponse<SearchResult>>> Search(
        [FromQuery] string? query = null,
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (string.IsNullOrWhiteSpace(query))
            return BadRequest("Query is required.");

        var results = await _searchService.SearchProductsAsync(query, lat, lng, page, pageSize, HttpContext.RequestAborted);
        return Ok(results);
    }

    [HttpGet("products/{productId:guid}/stores")]
    public async Task<ActionResult<List<StoreProductResult>>> GetProductStores(Guid productId)
    {
        var results = await _searchService.GetProductStoresAsync(productId, HttpContext.RequestAborted);
        return Ok(results);
    }
}
