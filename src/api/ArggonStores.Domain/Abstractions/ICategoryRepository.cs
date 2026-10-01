using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICategoryRepository : IRepository<Category>
{
    Task<List<Category>> GetWithChildrenAsync(CancellationToken cancellationToken = default);
    Task<List<Category>> GetAllWithParentNameAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a sibling category (same <paramref name="parentCategoryId"/>, root
    /// siblings included) already uses <paramref name="name"/>, compared
    /// case-insensitively and ignoring leading/trailing whitespace.
    /// <paramref name="excludeCategoryId"/> skips one row, so a category can be
    /// renamed to its own current name.
    /// </summary>
    Task<bool> ExistsWithNameAsync(
        string name,
        Guid? parentCategoryId,
        Guid? excludeCategoryId = null,
        CancellationToken cancellationToken = default);
}
