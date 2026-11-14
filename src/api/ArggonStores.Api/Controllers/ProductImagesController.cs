using ArggonStores.Api.RateLimiting;
using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Serves product image bytes from PostgreSQL. Anonymous by design: the storefront renders
/// product images without a session, and the URL carries an unguessable image id that is
/// safe to expose. <see cref="Shared.Products.ProductImageDto.Url"/> points here.
/// </summary>
[ApiController]
[Route("api/product-images")]
[AllowAnonymous]
public class ProductImagesController : ControllerBase
{
    /// <summary>
    /// Image ids are immutable (replacing an image inserts a new row with a new id), so
    /// responses may be cached by browsers and shared caches for a year — the practical
    /// maximum for <c>Cache-Control: max-age</c>.
    /// </summary>
    private const int ImmutableImageCacheSeconds = 31_536_000;

    private readonly IProductImageRepository _productImageRepository;

    public ProductImagesController(IProductImageRepository productImageRepository)
    {
        _productImageRepository = productImageRepository;
    }

    /// <summary>
    /// Returns the image bytes with the content type detected when the image was stored.
    /// An unknown (or deleted) image id is a 404.
    /// </summary>
    [HttpGet("{imageId:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ResponseCache(Duration = ImmutableImageCacheSeconds, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> GetImage(Guid imageId)
    {
        var image = await _productImageRepository.GetContentAsync(imageId, HttpContext.RequestAborted);
        if (image is null)
            return NotFound();

        // The content type is detected from the file signature when the image is stored
        // (SVG and other active formats are rejected there), so the browser must never
        // sniff a different type for the bytes we serve back.
        Response.Headers["X-Content-Type-Options"] = "nosniff";

        return File(image.Data, image.ContentType);
    }
}
