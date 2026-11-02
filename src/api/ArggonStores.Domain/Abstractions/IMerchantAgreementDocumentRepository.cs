using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface IMerchantAgreementDocumentRepository
{
    Task<MerchantAgreementDocument?> GetAsync(
        MerchantAgreementDocumentType documentType,
        string version,
        string locale,
        CancellationToken cancellationToken = default);
}
