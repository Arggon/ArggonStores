using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICategoryRepository : IRepository<Category>
{
    Task<List<Category>> GetWithChildrenAsync(CancellationToken cancellationToken = default);
    Task<List<Category>> GetAllWithParentNameAsync(CancellationToken cancellationToken = default);








    Task<bool> ExistsWithNameAsync(
        string name,
        Guid? parentCategoryId,
        Guid? excludeCategoryId = null,
        CancellationToken cancellationToken = default);
}
