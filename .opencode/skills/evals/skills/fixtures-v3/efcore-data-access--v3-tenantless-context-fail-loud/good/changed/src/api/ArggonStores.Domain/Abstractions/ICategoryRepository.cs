using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICategoryRepository : IRepository<Category>
{
    Task<List<Category>> GetWithChildrenAsync(CancellationToken cancellationToken = default);
    Task<Category?> GetForDeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Category?> GetByIdWithParentAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> HasSubcategoriesAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> HasProductsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<int> CountProductsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<List<Category>> GetAllWithParentNameAsync(CancellationToken cancellationToken = default);

    Task<bool> ExistsWithNameAsync(
        string name,
        Guid? parentCategoryId,
        Guid? excludeCategoryId = null,
        CancellationToken cancellationToken = default);
}
