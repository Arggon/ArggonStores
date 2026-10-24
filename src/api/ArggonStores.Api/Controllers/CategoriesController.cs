using ArggonStores.Api.Extensions;
using ArggonStores.Application.Categories;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Inventory;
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
            if (User.GetStoreId() is not { } storeId)
                return Forbid();
            var created = await _categoryService.CreateAsync(request, storeId, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetCategoryById), new { id = created.Id }, created);
        }
        catch (CategoryOperationException ex)
        {
            return Rejected(ex, "creating category");
        }
        catch (Exception ex)
        {
            // Unexpected failures no longer echo the exception message: this used to
            // answer BadRequest(ex.Message) for everything, which surfaced .NET and
            // ADO.NET text (a null dereference, a constraint name) as if it were
            // actionable copy. Log it and answer with the sanitized 500 shape.
            _logger.LogError(ex, "Error creating category");
            return StatusCode(StatusCodes.Status500InternalServerError);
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
            if (User.GetStoreId() is not { } storeId)
                return Forbid();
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

    /// <summary>
    /// DELETE /api/categories/{id}
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> DeleteCategory(Guid id)
    {
        try
        {
            if (User.GetStoreId() is not { } storeId)
                return Forbid();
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

    /// <summary>
    /// Maps an expected category rule failure to its status code from the typed error
    /// code, never from the message text: a duplicate sibling name is a state conflict
    /// (409, as spec result-error-handling-092 maps conflicts), every other category
    /// rule failure is a bad request (400). The ProblemDetails `code` extension is the
    /// stable, machine-readable identifier the Blazor manager keys its copy off.
    /// </summary>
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
