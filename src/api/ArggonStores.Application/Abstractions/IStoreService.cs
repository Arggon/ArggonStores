using ArggonStores.Application.DTOs;

namespace ArggonStores.Application.Abstractions;

public interface IStoreService
{
    Task<List<StoreSummaryDto>> GetAllAsync();
    Task<List<StoreSummaryDto>> GetActiveStoresAsync();
    Task<StoreDto?> GetByIdAsync(Guid id);
    Task<StoreDto?> GetBySubdomainAsync(string subdomain);
    Task<StoreDto> CreateAsync(CreateStoreDto request);
    Task<RegisterStoreResponseDto> RegisterAsync(CreateStoreDto request);
    Task<StoreDto?> UpdateAsync(Guid id, UpdateStoreDto request);
    Task<bool> DeleteAsync(Guid id);
}
