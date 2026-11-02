using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStoreCrudService
{
    Task<QueryResult<StoreDto>> GetStoreAsync(Guid id, CancellationToken ct = default);
    Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request, CancellationToken ct = default);
    Task<MerchantAgreementCurrentVersionsDto> GetAgreementVersionsAsync(string? locale = null, CancellationToken ct = default);
    Task<MerchantAgreementAcceptanceStatusDto> GetAgreementAcceptanceAsync(Guid storeId, CancellationToken ct = default);
    Task<MerchantAgreementAcceptedDocumentDto?> GetAcceptedTermsDocumentAsync(Guid storeId, CancellationToken ct = default);
    Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request, CancellationToken ct = default);
    Task DeleteStoreAsync(Guid id, CancellationToken ct = default);
}
