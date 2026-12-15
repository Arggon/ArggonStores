using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IFederatedStoreRepository
{
    Task<FederatedStore?> GetByInstanceIdAsync(Guid instanceId, CancellationToken cancellationToken = default);

    Task<FederatedStore?> GetActiveStoreBySubdomainAsync(string subdomain, DateTime minHeartbeatUtc, CancellationToken cancellationToken = default);

    Task<List<FederatedStore>> GetActiveStoresAsync(DateTime minHeartbeatUtc, CancellationToken cancellationToken = default);

    Task<List<FederatedCatalogItem>> SearchActiveCatalogAsync(string query, DateTime minHeartbeatUtc, CancellationToken cancellationToken = default);

    Task AddAsync(FederatedStore store, CancellationToken cancellationToken = default);

    Task ReplaceCatalogItemsAsync(Guid federatedStoreId, IReadOnlyList<FederatedCatalogItem> items, CancellationToken cancellationToken = default);
}
