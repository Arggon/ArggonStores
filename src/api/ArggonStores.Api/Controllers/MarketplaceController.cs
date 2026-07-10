using ArggonStores.Application.Abstractions;
using ArggonStores.Application.DTOs;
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
    public async Task<ActionResult<List<SearchResult>>> Search(
        [FromQuery] string? query = null,
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null)
    {
        if (string.IsNullOrWhiteSpace(query))
            return BadRequest("Query is required.");

        var results = await _searchService.SearchProductsAsync(query, lat, lng);
        return Ok(results);
    }

    [HttpGet("products/{productId:guid}/stores")]
    public async Task<ActionResult<List<StoreProductResult>>> GetProductStores(Guid productId)
    {
        var results = await _searchService.GetProductStoresAsync(productId);
        return Ok(results);
    }
}
