using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreProductPriceRepository : IRepository<StoreProductPrice>
{
    Task<StoreProductPrice?> GetByStoreAndProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<List<ProductPriceHistory>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<List<StoreProductPrice>> GetPricesForProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default);
    Task AddPriceHistoryAsync(ProductPriceHistory history, CancellationToken cancellationToken = default);
}
