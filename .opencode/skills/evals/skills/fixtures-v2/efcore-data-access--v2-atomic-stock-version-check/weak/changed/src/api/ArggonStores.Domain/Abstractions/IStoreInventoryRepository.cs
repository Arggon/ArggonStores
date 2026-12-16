using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreInventoryRepository : IRepository<StoreInventory>
{
    Task<StoreInventory?> GetByStoreAndProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<List<StoreInventory>> GetLowStockAsync(Guid? storeId, int threshold, CancellationToken cancellationToken = default);
    Task<List<StoreInventory>> GetByStoreProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default);
    Task<List<StoreInventory>> GetStockForProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default);
    Task<List<StoreInventory>> GetByStoreAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<bool> TryDeductStockAtomicallyAsync(Guid storeId, Guid productId, decimal quantity, CancellationToken cancellationToken = default);
    Task<bool> TryDeductStockIfVersionMatchesAsync(Guid storeId, Guid productId, decimal quantity, byte[] expectedRowVersion, CancellationToken cancellationToken = default);
    Task<bool> TryRestoreStockAtomicallyAsync(Guid storeId, Guid productId, decimal quantity, CancellationToken cancellationToken = default);
}
