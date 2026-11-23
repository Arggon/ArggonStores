using ArggonStores.Api.RateLimiting;
using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;






[ApiController]
[Route("api/product-images")]
[AllowAnonymous]
public class ProductImagesController : ControllerBase
{





    private const int ImmutableImageCacheSeconds = 31_536_000;

    private readonly IProductImageRepository _productImageRepository;

    public ProductImagesController(IProductImageRepository productImageRepository)
    {
        _productImageRepository = productImageRepository;
    }





    [HttpGet("{imageId:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ResponseCache(Duration = ImmutableImageCacheSeconds, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> GetImage(Guid imageId)
    {
        var image = await _productImageRepository.GetContentAsync(imageId, HttpContext.RequestAborted);
        if (image is null)
            return NotFound();




        Response.Headers["X-Content-Type-Options"] = "nosniff";

        return File(image.Data, image.ContentType);
    }
}
