
using ErrorOr;

namespace ArggonStores.Application.Stores;

public interface IStoreService
{
    Task<StoreSummaryDto?> GetSummaryByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<List<StoreSummaryDto>> GetActiveStoresAsync(CancellationToken cancellationToken = default);
    Task<StoreDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<StoreDto?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreDto>> CreateAsync(CreateStoreDto request, CancellationToken cancellationToken = default);
    Task<ErrorOr<RegisterStoreResponseDto>> RegisterAsync(CreateStoreDto request, CancellationToken cancellationToken = default);
    Task<ErrorOr<StoreDto>> UpdateAsync(Guid id, UpdateStoreDto request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
