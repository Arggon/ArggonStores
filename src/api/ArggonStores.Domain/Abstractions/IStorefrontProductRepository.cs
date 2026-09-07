using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStorefrontProductRepository : IRepository<Product>
{
    Task<(List<Product> Items, int TotalCount)> GetActiveWithStockAsync(
        Guid? storeId, int page, int pageSize, string? search = null, Guid? categoryId = null, CancellationToken cancellationToken = default);
    Task<Product?> GetByIdWithStockAsync(Guid id, Guid? storeId, CancellationToken cancellationToken = default);
    Task<List<Product>> GetActiveByStoreAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<List<Category>> GetCategoriesWithActiveProductsAsync(Guid storeId, CancellationToken cancellationToken = default);
}
