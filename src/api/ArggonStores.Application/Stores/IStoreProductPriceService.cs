using ArggonStores.Domain.Entities;
using ErrorOr;

namespace ArggonStores.Application.Stores;

public interface IStoreProductPriceService
{
    Task<StoreProductPrice?> GetStoreProductPriceAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreProductPrice>> UpdateStoreProductPriceAsync(Guid storeId, Guid productId, decimal price, Guid? changedByUserId = null, CancellationToken cancellationToken = default);
    Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
}
