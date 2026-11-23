using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Application.Categories;

public interface ICategoryService
{
    Task<List<CategoryListDto>> GetAllCategoriesAsync(CancellationToken cancellationToken = default);
    Task<CategoryListDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);





    Task<CategoryListDto> CreateAsync(CreateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default);








    Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default);








    Task<bool> DeleteAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);
}
