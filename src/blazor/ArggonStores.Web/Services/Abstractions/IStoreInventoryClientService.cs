using ArggonStores.Shared.Inventory;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStoreInventoryClientService
{
    Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId, CancellationToken ct = default);
    Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request, CancellationToken ct = default);
}
