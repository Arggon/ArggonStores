using ArggonStores.Application.Stores;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/public/stores")]
public class PublicController : ControllerBase
{
    private readonly IStoreService _storeService;
    private readonly ILogger<PublicController> _logger;

    public PublicController(IStoreService storeService, ILogger<PublicController> logger)
    {
        _storeService = storeService;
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
            LogoUrl = store.LogoUrl,
            Latitude = store.Latitude,
            Longitude = store.Longitude,
            Subdomain = store.Subdomain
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
