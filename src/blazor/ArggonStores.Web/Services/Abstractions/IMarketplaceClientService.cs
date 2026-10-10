using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;

public interface IMarketplaceClientService
{
    Task<QueryResult<List<StoreSummaryDto>>> GetPublicStoresAsync(CancellationToken ct = default);
    Task<QueryResult<PublicStoreDto>> GetPublicStoreAsync(string subdomain, CancellationToken ct = default);
    Task<QueryResult<PaginatedResponse<SearchResult>>> SearchMarketplaceAsync(string query, int page = 1, int pageSize = 20, CancellationToken ct = default);
    Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(Guid productId, CancellationToken ct = default);
}
