using System.Security.Claims;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared;
using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/products")]
[Authorize]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly IStoreProductService _storeProductService;
    private readonly IStoreProductPriceService _storeProductPriceService;
    private readonly IUserRepository _userRepository;

    public ProductsController(IProductService productService, IStoreProductService storeProductService, IStoreProductPriceService storeProductPriceService, IUserRepository userRepository)
    {
        _productService = productService;
        _storeProductService = storeProductService;
        _storeProductPriceService = storeProductPriceService;
        _userRepository = userRepository;
    }

    private async Task<Guid?> GetCurrentUserStoreIdAsync()
    {
        var userIdValue = User.FindFirstValue("UserId")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdValue is null || !Guid.TryParse(userIdValue, out var userId))
            return null;
        var user = await _userRepository.GetByIdAsync(userId);
        return user?.StoreId;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedResponse<ProductDto>>> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] bool includeInactive = false)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var result = await _productService.GetProductsAsync(search, page, pageSize, categoryId, includeInactive, storeId);
        return Ok(result);
    }

    [HttpGet("barcode/{barcode}")]
    public async Task<ActionResult<ProductDto>> GetByBarcode(string barcode)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var product = await _productService.GetByBarcodeAsync(barcode, storeId);
        if (product is null)
            return NotFound();

        return Ok(product);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductDetailDto>> GetById(Guid id)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var product = await _productService.GetByIdAsync(id, storeId);
        if (product is null)
            return NotFound();

        return Ok(product);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<ProductDetailDto>> CreateProduct([FromBody] CreateProductRequest request)
    {
        try
        {
            var storeId = await GetCurrentUserStoreIdAsync();
            if (storeId is null)
                return Forbid();
            var created = await _productService.CreateAsync(request, storeId);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<ProductDetailDto>> UpdateProduct(Guid id, [FromBody] UpdateProductRequest request)
    {
        try
        {
            var storeId = await GetCurrentUserStoreIdAsync();
            if (storeId is null)
                return Forbid();
            var userIdValue = User.FindFirstValue("UserId");
            Guid? userId = Guid.TryParse(userIdValue, out var parsedUserId) ? parsedUserId : null;
            var updated = await _productService.UpdateAsync(id, request, userId, storeId);

            if (updated is null)
                return NotFound();

            return Ok(updated);
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> DeleteProduct(Guid id)
    {
        var deleted = await _productService.SoftDeleteAsync(id);

        if (!deleted)
            return NotFound();

        return NoContent();
    }

    [HttpGet("top-selling")]
    public async Task<ActionResult<List<ProductDto>>> GetTopSelling()
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var result = await _productService.GetTopSellingAsync(storeId);
        return Ok(result);
    }

    [HttpGet("catalog")]
    public async Task<ActionResult<List<ProductCatalogDto>>> GetCatalog()
    {
        var products = await _productService.GetCatalogAsync();
        return Ok(products);
    }
}
