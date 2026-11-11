using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Legal;

public interface IMerchantAgreementAcceptanceService
{
    /// <summary>
    /// The single release-gate decision (<c>MerchantAgreement:Published</c>, default off): while
    /// false the Terms/DPA are drafts, so self-signup (<c>RegisterAsync</c>) and every acceptance
    /// write refuse. Every caller asks this instead of reading the options itself.
    /// </summary>
    bool IsPublished { get; }

    Task<MerchantAgreementCurrentVersionsDto> GetCurrentVersionsAsync(
        string? locale = null,
        CancellationToken cancellationToken = default);

    Task<MerchantAgreementAcceptanceStatusDto> GetStatusAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Latest accepted Merchant Agreement (Terms) snapshot for the store, or null when none /
    /// the published body no longer matches the acceptance SHA (#1064b durable medium).
    /// </summary>
    Task<MerchantAgreementAcceptedDocumentDto?> GetAcceptedTermsDocumentAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>True when the store has accepted both currently published document versions.</summary>
    Task<bool> HasAcceptedCurrentAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records acceptance of whichever current documents the caller accepted (renewal / version bump).
    /// Server resolves DocumentSha256 + CheckboxLabelVersion from published snapshots.
    /// Records <paramref name="acceptedByRole"/> (no separate Owner role exists; Manager is the
    /// registering principal — Terms should state that the accepting Manager declares authority
    /// to bind El Comercio).
    /// </summary>
    Task<ErrorOr<MerchantAgreementAcceptanceStatusDto>> AcceptCurrentAsync(
        Guid storeId,
        Guid userId,
        UserRole acceptedByRole,
        AcceptMerchantAgreementDto request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds Terms + DPA acceptance rows for a brand-new store (same UoW as register). Caller saves.
    /// Uses the server clock value passed by StoreService (TimeProvider), never a client clock.
    /// </summary>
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
