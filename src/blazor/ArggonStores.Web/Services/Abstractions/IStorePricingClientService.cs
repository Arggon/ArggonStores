using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStorePricingClientService
{
    Task UpdateStoreProductPriceAsync(Guid storeId, Guid productId, UpdateStoreProductPriceRequest request, CancellationToken ct = default);
    Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken ct = default);
}
