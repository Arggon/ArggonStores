using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStoreCrudService
{
    Task<QueryResult<List<StoreSummaryDto>>> GetStoresAsync(CancellationToken ct = default);
    Task<QueryResult<StoreDto>> GetStoreAsync(Guid id, CancellationToken ct = default);
    Task<QueryResult<StoreDto>> GetStoreBySubdomainAsync(string subdomain, CancellationToken ct = default);
    Task<StoreDto> CreateStoreAsync(CreateStoreDto request, CancellationToken ct = default);
    Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request, CancellationToken ct = default);
    Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request, CancellationToken ct = default);
    Task DeleteStoreAsync(Guid id, CancellationToken ct = default);
}
