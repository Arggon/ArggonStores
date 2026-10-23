using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Application.Categories;

public interface ICategoryService
{
    Task<List<CategoryListDto>> GetAllCategoriesAsync(CancellationToken cancellationToken = default);
    Task<CategoryListDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a category. Throws <see cref="CategoryOperationException"/> when the name
    /// is empty, the parent does not exist, or a sibling already uses the name.
    /// </summary>
    Task<CategoryListDto> CreateAsync(CreateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a category; returns <c>null</c> when it does not exist. Throws
    /// <see cref="ArggonStores.Domain.Exceptions.CatalogOwnershipException"/> (403) when it exists
    /// but is not Store-owned by <paramref name="storeId"/> (the caller's claims store). Throws
    /// <see cref="CategoryOperationException"/> under the same rules as
    /// <see cref="CreateAsync"/>, the category itself excluded from the sibling check.
    /// </summary>
    Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a category; returns <c>false</c> when it does not exist. Throws
    /// <see cref="ArggonStores.Domain.Exceptions.CatalogOwnershipException"/> (403) when it exists
    /// but is not Store-owned by <paramref name="storeId"/> (the caller's claims store). Throws
    /// <see cref="CategoryOperationException"/> when products or subcategories still
    /// reference it.
    /// </summary>
    Task<bool> DeleteAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);
}
