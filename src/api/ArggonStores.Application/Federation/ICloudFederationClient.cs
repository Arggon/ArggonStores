using ArggonStores.Shared.Federation;

namespace ArggonStores.Application.Federation;

public interface ICloudFederationClient
{
    Task<RegisterFederatedStoreResponse> RegisterStoreAsync(
        string cloudEndpoint,
        RegisterFederatedStoreRequest request,
        CancellationToken cancellationToken = default);

    Task<SyncFederatedCatalogResponse> SyncCatalogAsync(
        string cloudEndpoint,
        Guid instanceId,
        string apiKey,
        SyncFederatedCatalogRequest request,
        CancellationToken cancellationToken = default);
}
