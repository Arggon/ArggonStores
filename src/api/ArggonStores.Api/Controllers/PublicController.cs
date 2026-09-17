using ArggonStores.Application.Stores;
using ArggonStores.Api.Filters;
using ArggonStores.Domain.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/public/stores")]
// Controller-level policy: both actions are anonymous reads. If a write ever
// lands here, move the attribute to the actions so it does not inherit the
// read budget (see spec rate-limiting, "Write policies keep their own budgets").
[EnableRateLimiting("PublicReadPolicy")]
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
    [OutputCache(PolicyName = "PublicRead")]
    [ResponseCache(CacheProfileName = "PublicRead")]
    [CacheSuccessfulResponsesOnly]
    public async Task<ActionResult<PublicStoreDto>> GetBySubdomain(string subdomain)
    {
        var store = await _storeService.GetBySubdomainAsync(subdomain, HttpContext.RequestAborted);

        if (store is null)
            return NotFound();

        var publicStore = new PublicStoreDto
        {
            Id = store.Id,
            Name = store.Name,
            Address = store.Address,
            Phone = store.Phone,
            Email = store.Email,
            Hours = store.Hours,
            FooterMessage = store.FooterMessage,
            LogoUrl = store.LogoUrl,
            Latitude = store.Latitude,
            Longitude = store.Longitude,
            Subdomain = store.Subdomain,
            // Trim here as well (task-issue-75): the validator requires non-empty
            // after trim, so normalization at the payload boundary keeps the public
            // values clean regardless of surrounding whitespace in configuration.
            CurrencySymbol = _posSettings.CurrencySymbol.Trim(),
            CurrencyCode = _posSettings.CurrencyCode.Trim()
        };

        return Ok(publicStore);
    }

    [HttpGet]
    [OutputCache(PolicyName = "PublicRead")]
    [ResponseCache(CacheProfileName = "PublicRead")]
    [CacheSuccessfulResponsesOnly]
    public async Task<ActionResult<List<StoreSummaryDto>>> GetAll()
    {
        var stores = await _storeService.GetActiveStoresAsync(HttpContext.RequestAborted);
        return Ok(stores);
    }
}
