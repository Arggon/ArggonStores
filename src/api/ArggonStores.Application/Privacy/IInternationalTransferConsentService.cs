using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Privacy;

namespace ArggonStores.Application.Privacy;

public interface IInternationalTransferConsentService
{
    InternationalTransferConsentConfig Current { get; }

    DataTransferConsentRejection? Reject(string? consentedTextVersion);

    DataTransferConsent? ForCustomer(Guid customerId, string? ipAddress, string? userAgent);

    DataTransferConsent? ForOrder(Guid orderId, Guid storeId, Guid? customerId, string? ipAddress, string? userAgent);

    DataTransferConsent? ForStore(Guid storeId, string? ipAddress, string? userAgent);
}
