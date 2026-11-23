using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Legal;

public interface IMerchantAgreementAcceptanceService
{





    bool IsPublished { get; }

    Task<MerchantAgreementCurrentVersionsDto> GetCurrentVersionsAsync(
        string? locale = null,
        CancellationToken cancellationToken = default);

    Task<MerchantAgreementAcceptanceStatusDto> GetStatusAsync(Guid storeId, CancellationToken cancellationToken = default);





    Task<MerchantAgreementAcceptedDocumentDto?> GetAcceptedTermsDocumentAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);


    Task<bool> HasAcceptedCurrentAsync(Guid storeId, CancellationToken cancellationToken = default);








    Task<ErrorOr<MerchantAgreementAcceptanceStatusDto>> AcceptCurrentAsync(
        Guid storeId,
        Guid userId,
        UserRole acceptedByRole,
        AcceptMerchantAgreementDto request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);





    Task RecordSignupAcceptancesAsync(
        Guid storeId,
        Guid userId,
        UserRole acceptedByRole,
        string? locale,
        DateTime acceptedAtUtc,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);
}
