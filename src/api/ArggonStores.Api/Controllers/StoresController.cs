using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Application.Inventory;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/stores")]
[Authorize]
[RequireStore]
public class StoresController : ControllerBase
{
    private readonly IStoreService _storeService;
    private readonly IStoreProductService _storeProductService;
    private readonly IStoreInventoryService _storeInventoryService;
    private readonly IStoreProductPriceService _storeProductPriceService;
    private readonly IStockVersionService _stockVersionService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly IMercadoPagoOAuthService _mercadoPagoOAuthService;
    private readonly IOptions<MercadoPagoApplicationSettings> _mercadoPagoApplicationOptions;
    private readonly ILogger<StoresController> _logger;

    public StoresController(
        IStoreService storeService,
        IStoreProductService storeProductService,
        IStoreInventoryService storeInventoryService,
        IStoreProductPriceService storeProductPriceService,
        IStockVersionService stockVersionService,
        IStoreSettingsService storeSettingsService,
        IMercadoPagoOAuthService mercadoPagoOAuthService,
        IOptions<MercadoPagoApplicationSettings> mercadoPagoApplicationOptions,
        ILogger<StoresController> logger)
    {
        _storeService = storeService;
        _storeProductService = storeProductService;
        _storeInventoryService = storeInventoryService;
        _storeProductPriceService = storeProductPriceService;
        _stockVersionService = stockVersionService;
        _storeSettingsService = storeSettingsService;
        _mercadoPagoOAuthService = mercadoPagoOAuthService;
        _mercadoPagoApplicationOptions = mercadoPagoApplicationOptions;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<StoreSummaryDto>>> GetAll()
    {
        var stores = await _storeService.GetAllAsync(HttpContext.RequestAborted);
        return Ok(stores);
    }

    [HttpGet("{id:guid}")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreDto>> GetById(Guid id)
    {
        var store = await _storeService.GetByIdAsync(id, HttpContext.RequestAborted);
        if (store is null)
            return NotFound();

        return Ok(store);
    }

    [HttpGet("{id:guid}/settings")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreSettingsDto>> GetSettings(Guid id)
    {
        var result = await _storeSettingsService.GetOrEnsureAsync(id, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error reading settings for store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }
        return Ok(result.Value);
    }

    [HttpPut("{id:guid}/settings")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreSettingsDto>> UpdateSettings(Guid id, [FromBody] UpdateStoreSettingsRequest request)
    {
        var result = await _storeSettingsService.UpdateAsync(id, request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error updating settings for store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }
        return Ok(result.Value);
    }

    [HttpGet("{id:guid}/settings/mercadopago/oauth/authorize")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<MercadoPagoOAuthAuthorizationUrlDto>> GetMercadoPagoAuthorizationUrl(Guid id)
    {
        var result = await _mercadoPagoOAuthService.GetAuthorizationUrlAsync(id, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error building MercadoPago authorization URL for store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }
        return Ok(result.Value);
    }

    [HttpGet("settings/mercadopago/oauth/callback")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<IActionResult> MercadoPagoOAuthCallback(
        [FromQuery] string? state,
        [FromQuery] string? code,
        [FromQuery] string? error,
        [FromQuery] string? error_description)
    {
        var redirectUri = _mercadoPagoApplicationOptions.Value.OAuthFailureRedirectUri;

        if (!string.IsNullOrWhiteSpace(error))
        {
            _logger.LogWarning(
                "MercadoPago OAuth callback rejected. Error: {Error}, Description: {Description}",
                error, error_description);
            return Redirect(AppendQuery(redirectUri, "oauth", "error"));
        }

        // MercadoPago echoes back the `state` parameter we sent on the authorize
        // URL; it carries the storeId because the redirect_uri must stay static.
        if (!Guid.TryParse(state, out var storeId))
        {
            _logger.LogWarning(
                "MercadoPago OAuth callback missing or invalid storeId in state. State: {State}",
                state);
            return Redirect(AppendQuery(redirectUri, "oauth", "error"));
        }

        var result = await _mercadoPagoOAuthService.HandleAuthorizationCallbackAsync(storeId, code ?? string.Empty, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("MercadoPago OAuth callback failed for store {StoreId}: {Error}", storeId, result.FirstError.Description);
            return Redirect(AppendQuery(redirectUri, "oauth", "error"));
        }

        redirectUri = _mercadoPagoApplicationOptions.Value.OAuthSuccessRedirectUri;
        return Redirect(AppendQuery(redirectUri, "oauth", "success"));
    }

    [HttpGet("subdomain/{subdomain}")]
    public async Task<ActionResult<StoreDto>> GetBySubdomain(string subdomain)
    {
        var store = await _storeService.GetBySubdomainAsync(subdomain, HttpContext.RequestAborted);
        if (store is null)
            return NotFound();

        return Ok(store);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreDto>> Create([FromBody] CreateStoreDto request)
    {
        // Typed result errors only (task-migrate-storescontroller-to-typed-result-errors):
        // no catch-and-echo of exception messages — coded errors are mapped by
        // ErrorHttpMapper and unexpected exceptions fall to the global handler's
        // generic 500.
        var result = await _storeService.CreateAsync(request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error creating store: {Error}", result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    public async Task<ActionResult<RegisterStoreResponseDto>> Register([FromBody] CreateStoreDto request)
    {
        // Typed result errors only (task-api-endurecer-register-con-errores-tipados):
        // known failures carry client-safe curated copy mapped by ErrorHttpMapper.
        // No catch — an unexpected exception here goes to the global exception
        // handler, which returns a generic 500 that never echoes exception detail
        // to this anonymous endpoint.
        var result = await _storeService.RegisterAsync(request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error registering store: {Error}", result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return StatusCode(201, result.Value);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreDto>> Update(Guid id, [FromBody] UpdateStoreDto request)
    {
        var result = await _storeService.UpdateAsync(id, request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error updating store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return Ok(result.Value);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult> Delete(Guid id)
    {
        var deleted = await _storeService.DeleteAsync(id, HttpContext.RequestAborted);
        if (!deleted)
            return NotFound();

        return NoContent();
    }

    [HttpGet("{storeId:guid}/version")]
    public async Task<ActionResult> GetStockVersion(Guid storeId)
    {
        var stockVersion = await _stockVersionService.GetAsync(storeId, HttpContext.RequestAborted);
        return Ok(new { stockVersion });
    }

    [HttpGet("{storeId:guid}/products")]
    public async Task<ActionResult<List<ProductDto>>> GetProducts(Guid storeId)
    {
        try
        {
            var products = await _storeProductService.GetProductsAsync(storeId, HttpContext.RequestAborted);
            return Ok(products);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error getting products for store {StoreId}", storeId);
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("{storeId:guid}/products")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<ProductDto>>> SelectProducts(Guid storeId, [FromBody] SelectProductsRequest request)
    {
        try
        {
            var products = await _storeProductService.SelectProductsAsync(storeId, request, HttpContext.RequestAborted);
            return Ok(products);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error selecting products for store {StoreId}", storeId);
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{storeId:guid}/products/{productId:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> RemoveProduct(Guid storeId, Guid productId)
    {
        var removed = await _storeProductService.RemoveProductAsync(storeId, productId, HttpContext.RequestAborted);
        if (!removed)
            return NotFound();

        return NoContent();
    }

    [HttpGet("{storeId:guid}/inventory")]
    public async Task<ActionResult<List<InventoryDto>>> GetInventory(Guid storeId)
    {
        var inventory = await _storeInventoryService.GetInventoryAsync(storeId, HttpContext.RequestAborted);
        return Ok(inventory);
    }

    [HttpGet("{storeId:guid}/inventory/{productId:guid}")]
    public async Task<ActionResult<InventoryDto>> GetInventoryItem(Guid storeId, Guid productId)
    {
        var item = await _storeInventoryService.GetInventoryItemAsync(storeId, productId, HttpContext.RequestAborted);
        if (item is null)
            return NotFound();

        return Ok(item);
    }

    [HttpPut("{storeId:guid}/inventory/{productId:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<InventoryDto>> UpdateInventory(Guid storeId, Guid productId, [FromBody] UpdateInventoryDto request)
    {
        try
        {
            var updated = await _storeInventoryService.UpdateInventoryAsync(storeId, productId, request, HttpContext.RequestAborted);
            return Ok(updated);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error updating inventory for store {StoreId} product {ProductId}", storeId, productId);
            return BadRequest(ex.Message);
        }
    }

    [HttpPut("{storeId:guid}/products/{productId:guid}/price")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreProductPriceDto>> UpdateStoreProductPrice(Guid storeId, Guid productId, [FromBody] UpdateStoreProductPriceRequest request)
    {
        try
        {
            var userId = User.GetUserId();

            var updated = await _storeProductPriceService.UpdateStoreProductPriceAsync(storeId, productId, request.Price, userId, HttpContext.RequestAborted);
            return Ok(new StoreProductPriceDto
            {
                Id = updated.Id,
                StoreId = updated.StoreId,
                ProductId = updated.ProductId,
                Price = updated.Price,
                UpdatedAt = updated.UpdatedAt
            });
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error updating price for store {StoreId} product {ProductId}", storeId, productId);
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("{storeId:guid}/products/{productId:guid}/price-history")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<PriceHistoryDto>>> GetPriceHistory(Guid storeId, Guid productId)
    {
        var history = await _storeProductPriceService.GetPriceHistoryAsync(storeId, productId, HttpContext.RequestAborted);
        return Ok(history);
    }

    private static string AppendQuery(string uri, string key, string value)
    {
        var separator = uri.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{uri}{separator}{key}={Uri.EscapeDataString(value)}";
    }
}
