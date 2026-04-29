using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/public/stores")]
public class PublicController : ControllerBase
{
    private readonly StoreService _storeService;

    public PublicController(StoreService storeService)
    {
        _storeService = storeService;
    }

    [HttpGet("{subdomain}")]
    public async Task<ActionResult<PublicStoreDto>> GetBySubdomain(string subdomain)
    {
        var store = await _storeService.GetBySubdomainAsync(subdomain);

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
        var stores = await _storeService.GetActiveStoresAsync();
        return Ok(stores);
    }
}