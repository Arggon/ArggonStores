
using ErrorOr;

namespace ArggonStores.Application.Inventory;

public interface IStoreInventoryService
{
    Task<List<InventoryDto>> GetInventoryAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<InventoryDto?> GetInventoryItemAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
    Task<ErrorOr<InventoryDto>> UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto dto, CancellationToken cancellationToken = default);
}
