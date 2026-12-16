using ArggonStores.Api.Auth;
using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using ErrorOr;
using Microsoft.AspNetCore.RateLimiting;
using ArggonStores.Application.Categories;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Authorize(Policy = StaffAuthDefaults.StoreScopePolicy)]
[RequireStore]
public class CategoriesController : ControllerBase
{
    private readonly ICategoryService _categoryService;
    private readonly ILogger<CategoriesController> _logger;

    public CategoriesController(ICategoryService categoryService, ILogger<CategoriesController> logger)
    {
        _categoryService = categoryService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<CategoryListDto>>> GetCategories()
    {
        var result = await _categoryService.GetAllCategoriesAsync(HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpPost]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<CategoryListDto>> CreateCategory([FromBody] CreateCategoryRequest request)
    {
        try
        {
            var storeId = User.GetRequiredStoreId();
            var created = await _categoryService.CreateAsync(request, storeId, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetCategoryById), new { id = created.Id }, created);
        }
        catch (CategoryOperationException ex)
        {
            return Rejected(ex, "creating category");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating category");
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    [HttpPost("{parentId:guid}/subcategories")]
    [Authorize(Roles = "Manager")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(typeof(CategoryListDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CategoryListDto>> CreateSubcategory(Guid parentId, [FromBody] CreateCategoryRequest request)
    {
        try
        {
            var storeId = User.GetRequiredStoreId();
            var created = await _categoryService.CreateAsync(new CreateCategoryRequest { Name = request.Name, ParentCategoryId = parentId }, storeId, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetCategoryById), new { id = created.Id }, created);
        }
        catch (CategoryOperationException ex)
        {
            _logger.LogWarning(ex, "Rejected creating subcategory under {ParentCategoryId} ({ErrorCode})", parentId, ex.ErrorCode);
            return this.ToActionResult(Error.Validation(ex.ErrorCode, ex.Message, new Dictionary<string, object> { [CategoryErrorCodes.CodeKey] = ex.ErrorCode }));
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CategoryListDto>> GetCategoryById(Guid id)
    {
        var category = await _categoryService.GetByIdAsync(id, HttpContext.RequestAborted);
        if (category is null)
            return NotFound();

        return Ok(category);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<CategoryListDto>> UpdateCategory(Guid id, [FromBody] UpdateCategoryRequest request)
    {
        try
        {
            var storeId = User.GetRequiredStoreId();
            var updated = await _categoryService.UpdateAsync(id, request, storeId, HttpContext.RequestAborted);
            if (updated is null)
                return NotFound();

            return Ok(updated);
        }
        catch (CatalogOwnershipException)
        {
            return Forbid();
        }
        catch (CategoryOperationException ex)
        {
            return Rejected(ex, $"updating category {id}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating category {CategoryId}", id);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> DeleteCategory(Guid id)
    {
        try
        {
            var storeId = User.GetRequiredStoreId();
            if (!await _categoryService.DeleteAsync(id, storeId, HttpContext.RequestAborted))
                return NotFound();

            return NoContent();
        }
        catch (CatalogOwnershipException)
        {
            return Forbid();
        }
        catch (CategoryOperationException ex)
        {
            return Rejected(ex, $"deleting category {id}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting category {CategoryId}", id);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    private ActionResult Rejected(CategoryOperationException ex, string operation)
    {
        var statusCode = ex.ErrorCode == CategoryErrorCodes.DuplicateName
            ? StatusCodes.Status409Conflict
            : StatusCodes.Status400BadRequest;

        var problem = new ProblemDetails
        {
            Title = "Bad Request",
            Type = "about:blank",
            Detail = ex.Message,
            Status = statusCode
        };
        problem.Extensions[CategoryErrorCodes.CodeKey] = ex.ErrorCode;

        _logger.LogWarning(ex, "Rejected {Operation} ({ErrorCode})", operation, ex.ErrorCode);

        return statusCode == StatusCodes.Status409Conflict ? Conflict(problem) : BadRequest(problem);
    }
}
