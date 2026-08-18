
namespace ArggonStores.Application.Categories;

public interface ICategoryService
{
    Task<List<CategoryListDto>> GetAllCategoriesAsync(CancellationToken cancellationToken = default);
    Task<CategoryListDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<CategoryListDto> CreateAsync(CreateCategoryRequest request, CancellationToken cancellationToken = default);
    Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request, CancellationToken cancellationToken = default);
    Task<(bool success, string? error)> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
