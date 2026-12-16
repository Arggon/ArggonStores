[ApiController]
[Route("api/categories")]
[Authorize(Policy = StaffAuthDefaults.StoreScopePolicy)]
[RequireStore]
public class CategoriesController : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(typeof(PaginatedResponse<CategoryListDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PaginatedResponse<CategoryListDto>>> GetCategories([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var (normalizedPage, normalizedSize) = Pagination.Normalize(page, pageSize);
        return Ok(await _categoryService.GetPageAsync(normalizedPage, normalizedSize, ct));
    }
}
