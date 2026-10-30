using ArggonStores.Application.Stores;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Api.Filters;
using ArggonStores.Domain.Configuration;
using Microsoft.AspNetCore.Authorization;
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
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicRead)]
public class PublicController : ControllerBase
{
    private readonly IStoreService _storeService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly PosSettings _posSettings;
    private readonly ITenantContext _tenantContext;
    private readonly ILogger<PublicController> _logger;

    public PublicController(
        IStoreService storeService,
        IStoreSettingsService storeSettingsService,
        IOptions<PosSettings> posSettings,
        ITenantContext tenantContext,
        ILogger<PublicController> logger)
    {
        _storeService = storeService;
        _storeSettingsService = storeSettingsService;
        _posSettings = posSettings.Value;
        _tenantContext = tenantContext;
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

        // ADR-0008 / #1006 S2: StoreSettings is ITenantScoped; anonymous public
        // reads must RunAs the resolved store (Store itself stays global).
        StoreSettingsDto? settings;
        using (_tenantContext.RunAs(store.Id, "public-store-by-subdomain"))
        {
            // Read-only settings lookup (no ensure-write on a public path): the
            // capability flags default to enabled when the store has no row.
            settings = await _storeSettingsService.GetAsync(store.Id, HttpContext.RequestAborted);
        }

        var publicStore = PublicStoreMapper.ToPublicStoreDto(store, _posSettings, settings);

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
