using ArggonStores.Shared.Federation;

namespace ArggonStores.Application.Federation;

public interface ICloudFederationSyncCoordinator
{
    Task<FederationStatusDto> GetStatusAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task<FederationStatusDto> RegisterOrSyncStoreAsync(
        Guid storeId,
        string? publicStorefrontUrlOverride = null,
        CancellationToken cancellationToken = default);

    Task<int> SyncAllActiveStoresAsync(CancellationToken cancellationToken = default);
}
