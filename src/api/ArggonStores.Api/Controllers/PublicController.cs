using ArggonStores.Application.Stores;
using ArggonStores.Domain.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/public/stores")]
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
            CurrencySymbol = _posSettings.CurrencySymbol,
            CurrencyCode = _posSettings.CurrencyCode
        };

        return Ok(publicStore);
    }

    [HttpGet]
    public async Task<ActionResult<List<StoreSummaryDto>>> GetAll()
    {
        var stores = await _storeService.GetActiveStoresAsync(HttpContext.RequestAborted);
        return Ok(stores);
    }
}
