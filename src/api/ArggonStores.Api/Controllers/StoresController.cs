using System.Security.Claims;
using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/stores")]
[Authorize]
public class StoresController : ControllerBase
{
    private readonly StoreService _storeService;
    private readonly StoreProductService _storeProductService;
    private readonly StoreInventoryService _storeInventoryService;
    private readonly StoreProductPriceService _storeProductPriceService;
    private readonly PosDbContext _context;

    public StoresController(StoreService storeService, StoreProductService storeProductService, StoreInventoryService storeInventoryService, StoreProductPriceService storeProductPriceService, PosDbContext context)
    {
        _storeService = storeService;
        _storeProductService = storeProductService;
        _storeInventoryService = storeInventoryService;
        _storeProductPriceService = storeProductPriceService;
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<List<StoreSummaryDto>>> GetAll()
    {
        var stores = await _storeService.GetAllAsync();
        return Ok(stores);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<StoreDto>> GetById(Guid id)
    {
        var store = await _storeService.GetByIdAsync(id);

        if (store is null)
            return NotFound();

        return Ok(store);
    }

    [HttpGet("subdomain/{subdomain}")]
    public async Task<ActionResult<StoreDto>> GetBySubdomain(string subdomain)
    {
        var store = await _storeService.GetBySubdomainAsync(subdomain);

        if (store is null)
            return NotFound();

        return Ok(store);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreDto>> Create([FromBody] CreateStoreDto request)
    {
        try
        {
            var created = await _storeService.CreateAsync(request);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<RegisterStoreResponseDto>> Register([FromBody] CreateStoreDto request)
    {
        try
        {
            var result = await _storeService.RegisterAsync(request);
            return StatusCode(201, result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreDto>> Update(Guid id, [FromBody] UpdateStoreDto request)
    {
        try
        {
            var updated = await _storeService.UpdateAsync(id, request);

            if (updated is null)
                return NotFound();

            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> Delete(Guid id)
    {
        var deleted = await _storeService.DeleteAsync(id);

        if (!deleted)
            return NotFound();

        return NoContent();
    }

    [HttpGet("{storeId:guid}/products")]
    public async Task<ActionResult<List<ProductDto>>> GetProducts(Guid storeId)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        try
        {
            var products = await _storeProductService.GetProductsAsync(storeId);
            return Ok(products);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("{storeId:guid}/products")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<ProductDto>>> SelectProducts(Guid storeId, [FromBody] SelectProductsRequest request)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        try
        {
            var products = await _storeProductService.SelectProductsAsync(storeId, request);
            return Ok(products);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{storeId:guid}/products/{productId:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> RemoveProduct(Guid storeId, Guid productId)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        var removed = await _storeProductService.RemoveProductAsync(storeId, productId);

        if (!removed)
            return NotFound();

        return NoContent();
    }

    [HttpGet("{storeId:guid}/inventory")]
    public async Task<ActionResult<List<InventoryDto>>> GetInventory(Guid storeId)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        var inventory = await _storeInventoryService.GetInventoryAsync(storeId);
        return Ok(inventory);
    }

    [HttpGet("{storeId:guid}/inventory/{productId:guid}")]
    public async Task<ActionResult<InventoryDto>> GetInventoryItem(Guid storeId, Guid productId)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        var item = await _storeInventoryService.GetInventoryItemAsync(storeId, productId);

        if (item is null)
            return NotFound();

        return Ok(item);
    }

    [HttpPut("{storeId:guid}/inventory/{productId:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<InventoryDto>> UpdateInventory(Guid storeId, Guid productId, [FromBody] UpdateInventoryDto request)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        try
        {
            var updated = await _storeInventoryService.UpdateInventoryAsync(storeId, productId, request);
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPut("{storeId:guid}/products/{productId:guid}/price")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreProductPriceDto>> UpdateStoreProductPrice(Guid storeId, Guid productId, [FromBody] UpdateStoreProductPriceRequest request)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        try
        {
            var userIdValue = User.FindFirstValue("UserId");
            Guid? userId = Guid.TryParse(userIdValue, out var parsedUserId) ? parsedUserId : null;

            var updated = await _storeProductPriceService.UpdateStoreProductPriceAsync(storeId, productId, request.Price, userId);
            return Ok(new StoreProductPriceDto
            {
                Id = updated.Id,
                StoreId = updated.StoreId,
                ProductId = updated.ProductId,
                Price = updated.Price,
                UpdatedAt = updated.UpdatedAt
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("{storeId:guid}/products/{productId:guid}/price-history")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<PriceHistoryDto>>> GetPriceHistory(Guid storeId, Guid productId)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        if (!userStoreId.HasValue || userStoreId.Value != storeId)
            return Forbid();

        var history = await _storeProductPriceService.GetPriceHistoryAsync(storeId, productId);
        return Ok(history);
    }

    private async Task<Guid?> GetCurrentUserStoreIdAsync()
    {
        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
            return null;

        var user = await _context.Users.FindAsync(userId);
        return user?.StoreId;
    }
}