using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Stores;

public interface IStoreSettingsService
{



    Task<StoreSettingsDto?> GetAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreSettingsDto>> GetOrEnsureAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreSettingsDto>> UpdateAsync(Guid storeId, UpdateStoreSettingsRequest request, CancellationToken cancellationToken = default);
}
