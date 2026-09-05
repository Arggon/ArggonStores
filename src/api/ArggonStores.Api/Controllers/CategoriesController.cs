using ArggonStores.Application.Categories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Authorize]
public class CategoriesController : ControllerBase
{
    private readonly ICategoryService _categoryService;
    private readonly ILogger<CategoriesController> _logger;

    public CategoriesController(ICategoryService categoryService, ILogger<CategoriesController> logger)
    {
        _categoryService = categoryService;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/categories
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<CategoryListDto>>> GetCategories()
    {
        var result = await _categoryService.GetAllCategoriesAsync(HttpContext.RequestAborted);
        return Ok(result);
    }

    /// <summary>
    /// POST /api/categories
    /// </summary>
    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<CategoryListDto>> CreateCategory([FromBody] CreateCategoryRequest request)
    {
        try
        {
            var created = await _categoryService.CreateAsync(request, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetCategoryById), new { id = created.Id }, created);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error creating category");
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// GET /api/categories/{id}
    /// </summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CategoryListDto>> GetCategoryById(Guid id)
    {
        var category = await _categoryService.GetByIdAsync(id, HttpContext.RequestAborted);
        if (category is null)
            return NotFound();

        return Ok(category);
    }

    /// <summary>
    /// PUT /api/categories/{id}
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<CategoryListDto>> UpdateCategory(Guid id, [FromBody] UpdateCategoryRequest request)
    {
        try
        {
            var updated = await _categoryService.UpdateAsync(id, request, HttpContext.RequestAborted);
            if (updated is null)
                return NotFound();

            return Ok(updated);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error updating category {CategoryId}", id);
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// DELETE /api/categories/{id}
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> DeleteCategory(Guid id)
    {
        var (success, error) = await _categoryService.DeleteAsync(id, HttpContext.RequestAborted);

        if (!success && error is null)
            return NotFound();

        if (!success)
            return BadRequest(error);

        return NoContent();
    }
}
