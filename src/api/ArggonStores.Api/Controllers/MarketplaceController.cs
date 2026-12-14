using ArggonStores.Application.Common;
using ArggonStores.Application.Marketplace;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/marketplace")]
[Authorize]
[RequireCapability(Capability.Marketplace)]
public class MarketplaceController : ControllerBase
{
    private readonly IMarketplaceSearchService _searchService;
    private readonly ILogger<MarketplaceController> _logger;

    public MarketplaceController(IMarketplaceSearchService searchService, ILogger<MarketplaceController> logger)
    {
        _searchService = searchService;
        _logger = logger;
    }

    [HttpGet("search")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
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
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<List<StoreProductResult>>> GetProductStores(Guid productId)
    {
        var results = await _searchService.GetProductStoresAsync(productId, HttpContext.RequestAborted);
        return Ok(results);
    }
}
