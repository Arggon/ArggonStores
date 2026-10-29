using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface IMerchantAgreementAcceptanceRepository
{
    void Add(MerchantAgreementAcceptance acceptance);

    /// <summary>
    /// Latest acceptance for each requested document type in the store (tenant-scoped).
    /// Missing types are absent from the dictionary.
    /// </summary>
    Task<IReadOnlyDictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>> GetLatestByStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    Task<List<MerchantAgreementAcceptance>> ListByStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);
}
