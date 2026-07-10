using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Abstractions;

public interface IStoreProductPriceService
{
    Task<StoreProductPrice?> GetStoreProductPriceAsync(Guid storeId, Guid productId);
    Task<StoreProductPrice> UpdateStoreProductPriceAsync(Guid storeId, Guid productId, decimal price, Guid? changedByUserId = null);
    Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid storeId, Guid productId);
}
