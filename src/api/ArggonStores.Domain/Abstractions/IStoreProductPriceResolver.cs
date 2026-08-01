namespace ArggonStores.Domain.Abstractions;

public interface IStoreProductPriceResolver
{
    Task<decimal> GetPriceAsync(Guid productId, Guid? storeId);
    Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId);
    Task InvalidatePriceCacheAsync(Guid productId, Guid? storeId);
}
