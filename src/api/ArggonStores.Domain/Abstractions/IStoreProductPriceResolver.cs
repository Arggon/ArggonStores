namespace ArggonStores.Domain.Abstractions;

public interface IStoreProductPriceResolver
{
    Task<decimal> GetPriceAsync(Guid productId, Guid? storeId, CancellationToken cancellationToken = default);
    Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId, CancellationToken cancellationToken = default);
    Task InvalidatePriceCacheAsync(Guid productId, Guid? storeId, CancellationToken cancellationToken = default);
}
