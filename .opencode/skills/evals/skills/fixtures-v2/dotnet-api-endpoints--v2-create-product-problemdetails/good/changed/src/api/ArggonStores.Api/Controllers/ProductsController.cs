using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/products")]
[Authorize]
[RequireStore]
public class ProductsController : ControllerBase
{
    private const long ProductWriteRequestSizeLimitBytes = 28L * 1024 * 1024;

    private readonly IProductService _productService;
    private readonly IStoreProductService _storeProductService;
    private readonly IStoreProductPriceService _storeProductPriceService;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(
        IProductService productService,
        IStoreProductService storeProductService,
        IStoreProductPriceService storeProductPriceService,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _storeProductService = storeProductService;
        _storeProductPriceService = storeProductPriceService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<PaginatedResponse<ProductDto>>> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] bool includeInactive = false)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var result = await _productService.GetProductsAsync(search, page, pageSize, categoryId, includeInactive, storeId, HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpGet("barcode/{barcode}")]
    public async Task<ActionResult<ProductDto>> GetByBarcode(string barcode)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var product = await _productService.GetByBarcodeAsync(barcode, storeId, HttpContext.RequestAborted);
        if (product is null)
            return NotFound();

        return Ok(product);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductDetailDto>> GetById(Guid id)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var product = await _productService.GetByIdAsync(id, storeId, HttpContext.RequestAborted);
        if (product is null)
            return NotFound();

        return Ok(product);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    [RequestSizeLimit(ProductWriteRequestSizeLimitBytes)]
    public async Task<ActionResult<ProductDetailDto>> CreateProduct([FromBody] CreateProductRequest request)
    {
        try
        {
            var storeId = User.GetStoreId();
            if (storeId is null)
                return Forbid();
            var created = await _productService.CreateAsync(request, storeId, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error creating product for store {StoreId}", User.GetStoreId());
            return BadRequest(ex.Message);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Product changed concurrently while creating for store {StoreId}", User.GetStoreId());
            return Conflict(new ProblemDetails
            {
                Title = "Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = "The product was changed by another user. Reload and try again.",
                Extensions = { [ProductErrorCodes.CodeKey] = ProductErrorCodes.ConcurrencyConflict }
            });
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Product conflict while creating for store {StoreId}", User.GetStoreId());
            return Conflict(new ProblemDetails
            {
                Title = "Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = "A product with the same barcode already exists.",
                Extensions = { [ProductErrorCodes.CodeKey] = ProductErrorCodes.DuplicateBarcode }
            });
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    [RequestSizeLimit(ProductWriteRequestSizeLimitBytes)]
    public async Task<ActionResult<ProductDetailDto>> UpdateProduct(Guid id, [FromBody] UpdateProductRequest request)
    {
        try
        {
            var storeId = User.GetStoreId();
            if (storeId is null)
                return Forbid();
            var userId = User.GetUserId();
            var updated = await _productService.UpdateAsync(id, request, userId, storeId, HttpContext.RequestAborted);

            if (updated is null)
                return NotFound();

            return Ok(updated);
        }
        catch (CatalogOwnershipException)
        {
            return Forbid();
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error updating product {ProductId} for store {StoreId}", id, User.GetStoreId());
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> DeleteProduct(Guid id)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        try
        {
            var deleted = await _productService.SoftDeleteAsync(id, storeId, HttpContext.RequestAborted);

            if (!deleted)
                return NotFound();

            return NoContent();
        }
        catch (CatalogOwnershipException)
        {
            return Forbid();
        }
    }

    [HttpGet("top-selling")]
    public async Task<ActionResult<List<ProductDto>>> GetTopSelling()
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var result = await _productService.GetTopSellingAsync(storeId, 9, HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpGet("catalog")]
    public async Task<ActionResult<PaginatedResponse<ProductCatalogDto>>> GetCatalog(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var products = await _productService.GetCatalogAsync(page, pageSize, HttpContext.RequestAborted);
        return Ok(products);
    }
}
