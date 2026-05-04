using System.Security.Claims;
using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/products")]
[Authorize]
public class ProductsController : ControllerBase
{
    private readonly ProductService _productService;
    private readonly StoreProductService _storeProductService;
    private readonly StoreProductPriceService _storeProductPriceService;
    private readonly PosDbContext _context;

    public ProductsController(ProductService productService, StoreProductService storeProductService, StoreProductPriceService storeProductPriceService, PosDbContext context)
    {
        _productService = productService;
        _storeProductService = storeProductService;
        _storeProductPriceService = storeProductPriceService;
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedResponse<ProductDto>>> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] bool includeInactive = false)
    {
        if (!await _context.Stores.AnyAsync())
        {
            var legacyResult = await _productService.GetProductsAsync(search, page, pageSize, categoryId, includeInactive);
            return Ok(legacyResult);
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var result = await _productService.GetProductsAsync(search, page, pageSize, categoryId, includeInactive, user.StoreId.Value);
        return Ok(result);
    }

    /// <summary>
    /// GET /api/products/barcode/{barcode}
    /// </summary>
    [HttpGet("barcode/{barcode}")]
    public async Task<ActionResult<ProductDto>> GetByBarcode(string barcode)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        var product = await _productService.GetByBarcodeAsync(barcode, userStoreId);

        if (product is null)
            return NotFound();

        return Ok(product);
    }

    /// <summary>
    /// GET /api/products/{id}
    /// </summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductDetailDto>> GetById(Guid id)
    {
        var userStoreId = await GetCurrentUserStoreIdAsync();
        var product = await _productService.GetByIdAsync(id, userStoreId);

        if (product is null)
            return NotFound();

        return Ok(product);
    }

    /// <summary>
    /// POST /api/products
    /// </summary>
    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<ProductDetailDto>> CreateProduct([FromBody] CreateProductRequest request)
    {
        try
        {
            var userStoreId = await GetCurrentUserStoreIdAsync();
            var created = await _productService.CreateAsync(request, userStoreId);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// PUT /api/products/{id}
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<ProductDetailDto>> UpdateProduct(Guid id, [FromBody] UpdateProductRequest request)
    {
        try
        {
            var storesExist = await _context.Stores.AnyAsync();
            var userStoreId = await GetCurrentUserStoreIdAsync();

            if (storesExist && !userStoreId.HasValue)
                return Forbid();

            if (userStoreId.HasValue)
            {
                var product = await _context.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
                if (product is null)
                    return NotFound();
                if (product.Price != request.Price)
                    return Forbid();
            }

            var userIdValue = User.FindFirstValue("UserId");
            Guid? userId = Guid.TryParse(userIdValue, out var parsedUserId) ? parsedUserId : null;
            var updated = await _productService.UpdateAsync(id, request, userId, userStoreId);

            if (updated is null)
                return NotFound();

            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// DELETE /api/products/{id}
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> DeleteProduct(Guid id)
    {
        if (!await _context.Stores.AnyAsync())
        {
            var legacyDeleted = await _productService.SoftDeleteAsync(id);

            if (!legacyDeleted)
                return NotFound();

            return NoContent();
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        var deleted = await _storeProductService.RemoveProductAsync(user.StoreId.Value, id);

        if (!deleted)
            return NotFound();

        return NoContent();
    }

    [HttpGet("catalog")]
    public async Task<ActionResult<List<ProductCatalogDto>>> GetCatalog()
    {
        var products = await _productService.GetCatalogAsync();
        return Ok(products);
    }

    private async Task<Guid?> GetCurrentUserStoreIdAsync()
    {
        if (!await _context.Stores.AnyAsync())
            return null;

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
            return null;

        var user = await _context.Users.FindAsync(userId);
        return user?.StoreId;
    }
}

