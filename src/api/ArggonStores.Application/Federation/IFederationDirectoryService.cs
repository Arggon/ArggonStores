using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Federation;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;

namespace ArggonStores.Application.Federation;

public enum FederationSyncOutcome
{
    Ok,
    NotFound,
    Unauthorized,
    InvalidUrl,
    InvalidCuit
}

public sealed record FederationSyncResult(
    FederationSyncOutcome Outcome,
    SyncFederatedCatalogResponse? Response = null,
    string? Error = null);

public interface IFederationDirectoryService
{
    Task<RegisterFederatedStoreResponse> RegisterAsync(
        RegisterFederatedStoreRequest request,
        CancellationToken cancellationToken = default);

    Task<FederationSyncResult> SyncCatalogAsync(
        Guid instanceId,
        string apiKey,
        SyncFederatedCatalogRequest request,
        CancellationToken cancellationToken = default);

    Task<PaginatedResponse<MasterCatalogItemDto>> GetMasterCatalogAsync(
        int page = 1,
        int pageSize = 100,
        CancellationToken cancellationToken = default);

    Task<List<StoreSummaryDto>> GetActiveFederatedStoresAsync(
        CancellationToken cancellationToken = default);

    Task<PublicStoreDto?> GetActiveFederatedStoreBySubdomainAsync(
        string subdomain,
        PosSettings posSettings,
        CancellationToken cancellationToken = default);

    Task<List<SearchResult>> SearchFederatedProductsAsync(
        string query,
        double? lat,
        double? lng,
        CancellationToken cancellationToken = default);
}
