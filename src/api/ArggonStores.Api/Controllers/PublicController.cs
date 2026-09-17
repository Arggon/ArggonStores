using ArggonStores.Application.Stores;
using ArggonStores.Api.Filters;
using ArggonStores.Domain.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/public/stores")]
// Controller-level policy: both actions are anonymous reads. If a write ever
// lands here, move the attribute to the actions so it does not inherit the
// read budget (see spec rate-limiting, "Write policies keep their own budgets").
[EnableRateLimiting(RateLimitPolicies.PublicRead)]
public class PublicController : ControllerBase
{
    private readonly IStoreService _storeService;
    private readonly PosSettings _posSettings;
    private readonly ILogger<PublicController> _logger;

    public PublicController(IStoreService storeService, IOptions<PosSettings> posSettings, ILogger<PublicController> logger)
    {
        _storeService = storeService;
        _posSettings = posSettings.Value;
        _logger = logger;
    }

    [HttpGet("{subdomain}")]
    [OutputCache(PolicyName = CachePolicies.PublicRead)]
    [ResponseCache(CacheProfileName = CachePolicies.PublicRead)]
    [CacheSuccessfulResponsesOnly]
    public async Task<ActionResult<PublicStoreDto>> GetBySubdomain(string subdomain)
    {
        var store = await _storeService.GetBySubdomainAsync(subdomain, HttpContext.RequestAborted);

        if (store is null)
            return NotFound();

        var publicStore = PublicStoreMapper.ToPublicStoreDto(store, _posSettings);

        return Ok(publicStore);
    }

    [HttpGet]
    [OutputCache(PolicyName = CachePolicies.PublicRead)]
    [ResponseCache(CacheProfileName = CachePolicies.PublicRead)]
    [CacheSuccessfulResponsesOnly]
    public async Task<ActionResult<List<StoreSummaryDto>>> GetAll()
    {
        var stores = await _storeService.GetActiveStoresAsync(HttpContext.RequestAborted);
        return Ok(stores);
    }
}
