using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Application.Legal;

public interface IMerchantAgreementAcceptanceService
{
    MerchantAgreementCurrentVersionsDto GetCurrentVersions();

    Task<MerchantAgreementAcceptanceStatusDto> GetStatusAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>True when the store has accepted both currently published document versions.</summary>
    Task<bool> HasAcceptedCurrentAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records acceptance of whichever current documents the caller accepted (renewal / version bump).
    /// Rejects when neither flag is true, or when a flag is true but that document is already current
    /// (no-op is allowed: already-current flags are skipped without inserting a duplicate).
    /// At least one document must need re-acceptance, or both flags must be true for a fresh accept.
    /// </summary>
    Task<ErrorOr<MerchantAgreementAcceptanceStatusDto>> AcceptCurrentAsync(
        Guid storeId,
        Guid userId,
        AcceptMerchantAgreementDto request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds Terms + DPA acceptance rows for a brand-new store (same UoW as register). Caller saves.
    /// </summary>
    void RecordSignupAcceptances(
        Guid storeId,
        Guid userId,
        DateTime acceptedAtUtc,
        string? ipAddress,
        string? userAgent);
}
