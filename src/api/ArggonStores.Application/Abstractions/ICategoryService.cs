using ArggonStores.Application.DTOs;

namespace ArggonStores.Application.Abstractions;

public interface ICategoryService
{
    Task<List<CategoryListDto>> GetAllCategoriesAsync();
    Task<CategoryListDto?> GetByIdAsync(Guid id);
    Task<CategoryListDto> CreateAsync(CreateCategoryRequest request);
    Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request);
    Task<(bool success, string? error)> DeleteAsync(Guid id);
}
