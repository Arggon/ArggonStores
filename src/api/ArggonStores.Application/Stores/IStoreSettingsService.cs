using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Stores;

public interface IStoreSettingsService
{
    /// <summary>
    /// Read-only lookup; <c>null</c> when the store has no settings row (no writes).
    /// </summary>
    Task<StoreSettingsDto?> GetAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreSettingsDto>> GetOrEnsureAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreSettingsDto>> UpdateAsync(Guid storeId, UpdateStoreSettingsRequest request, CancellationToken cancellationToken = default);
}
