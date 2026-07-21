using ArggonStores.Shared;

namespace ArggonStores.Application.Abstractions;

public interface IStoreInventoryService
{
    Task<List<InventoryDto>> GetInventoryAsync(Guid storeId);
    Task<InventoryDto?> GetInventoryItemAsync(Guid storeId, Guid productId);
    Task<InventoryDto> UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto dto);
}
