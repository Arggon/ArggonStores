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
[RequireMarketplaceEnabled]
public class MarketplaceController : ControllerBase
{
    private readonly IMarketplaceSearchService _searchService;
    private readonly ILogger<MarketplaceController> _logger;
    private readonly IDeploymentModePolicy? _deploymentModePolicy;

    public MarketplaceController(
        IMarketplaceSearchService searchService,
        ILogger<MarketplaceController> logger,
        IDeploymentModePolicy? deploymentModePolicy = null)
    {
        _searchService = searchService;
        _logger = logger;
        _deploymentModePolicy = deploymentModePolicy;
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
        if (_deploymentModePolicy is { IsMarketplaceEnabled: false })
            return NotFound();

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
        if (_deploymentModePolicy is { IsMarketplaceEnabled: false })
            return NotFound();

        var results = await _searchService.GetProductStoresAsync(productId, HttpContext.RequestAborted);
        return Ok(results);
    }
}
