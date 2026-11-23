using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface IMerchantAgreementAcceptanceRepository
{
    void Add(MerchantAgreementAcceptance acceptance);





    Task<IReadOnlyDictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>> GetLatestByStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    Task<List<MerchantAgreementAcceptance>> ListByStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);
}
