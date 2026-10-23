using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreProductRepository : IRepository<StoreProduct>
{
    Task<StoreProduct?> GetByStoreAndProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<(List<StoreProduct> Items, int TotalCount)> GetByStorePaginatedAsync(Guid storeId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<List<Guid>> GetActiveProductIdsAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<List<StoreProduct>> GetByStoreAndProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default);
    Task RemoveProductFromStoreAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);

    /// <summary>True when the store has an active link to the product (issue #729 edit check).</summary>
    Task<bool> ExistsActiveAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
}
