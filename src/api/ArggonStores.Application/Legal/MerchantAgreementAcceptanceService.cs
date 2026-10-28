using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Legal;

public sealed class MerchantAgreementAcceptanceService : IMerchantAgreementAcceptanceService
{
    private readonly IMerchantAgreementAcceptanceRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly MerchantAgreementOptions _options;

    public MerchantAgreementAcceptanceService(
        IMerchantAgreementAcceptanceRepository repository,
        IUnitOfWork unitOfWork,
        IOptions<MerchantAgreementOptions> options)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _options = options.Value;
    }

    public MerchantAgreementCurrentVersionsDto GetCurrentVersions() =>
        new()
        {
            TermsVersion = _options.TermsVersion,
            DpaVersion = _options.DpaVersion,
        };

    public async Task<MerchantAgreementAcceptanceStatusDto> GetStatusAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        return MapStatus(latest);
    }

    public async Task<bool> HasAcceptedCurrentAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(storeId, cancellationToken);
        return status.AllCurrent;
    }

    public async Task<ErrorOr<MerchantAgreementAcceptanceStatusDto>> AcceptCurrentAsync(
        Guid storeId,
        Guid userId,
        AcceptMerchantAgreementDto request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (!request.AcceptTerms && !request.AcceptDpa)
        {
            return Error.Validation(
                "MerchantAgreement.AcceptanceRequired",
                "Accept the Merchant Agreement and/or the DPA to continue.");
        }

        var latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        var now = DateTime.UtcNow;
        var inserted = 0;

        if (request.AcceptTerms && !IsCurrent(latest, MerchantAgreementDocumentType.Terms, _options.TermsVersion))
        {
            _repository.Add(MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Terms, _options.TermsVersion, now, ipAddress, userAgent));
            inserted++;
        }

        if (request.AcceptDpa && !IsCurrent(latest, MerchantAgreementDocumentType.Dpa, _options.DpaVersion))
        {
            _repository.Add(MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Dpa, _options.DpaVersion, now, ipAddress, userAgent));
            inserted++;
        }

        if (inserted == 0)
        {
            // Both already current (or the flagged docs were already current).
            return MapStatus(latest);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        return MapStatus(latest);
    }

    public void RecordSignupAcceptances(
        Guid storeId,
        Guid userId,
        DateTime acceptedAtUtc,
        string? ipAddress,
        string? userAgent)
    {
        _repository.Add(MerchantAgreementAcceptance.Create(
            storeId, userId, MerchantAgreementDocumentType.Terms, _options.TermsVersion, acceptedAtUtc, ipAddress, userAgent));
        _repository.Add(MerchantAgreementAcceptance.Create(
            storeId, userId, MerchantAgreementDocumentType.Dpa, _options.DpaVersion, acceptedAtUtc, ipAddress, userAgent));
    }

    private MerchantAgreementAcceptanceStatusDto MapStatus(
        IReadOnlyDictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance> latest)
    {
        latest.TryGetValue(MerchantAgreementDocumentType.Terms, out var terms);
        latest.TryGetValue(MerchantAgreementDocumentType.Dpa, out var dpa);
        var termsCurrent = terms is not null
            && string.Equals(terms.DocumentVersion, _options.TermsVersion, StringComparison.Ordinal);
        var dpaCurrent = dpa is not null
            && string.Equals(dpa.DocumentVersion, _options.DpaVersion, StringComparison.Ordinal);

        return new MerchantAgreementAcceptanceStatusDto
        {
            CurrentTermsVersion = _options.TermsVersion,
            CurrentDpaVersion = _options.DpaVersion,
            AcceptedTermsVersion = terms?.DocumentVersion,
            AcceptedDpaVersion = dpa?.DocumentVersion,
            TermsAcceptedAtUtc = terms is null ? null : new DateTimeOffset(DateTime.SpecifyKind(terms.AcceptedAtUtc, DateTimeKind.Utc)),
            DpaAcceptedAtUtc = dpa is null ? null : new DateTimeOffset(DateTime.SpecifyKind(dpa.AcceptedAtUtc, DateTimeKind.Utc)),
            TermsCurrent = termsCurrent,
            DpaCurrent = dpaCurrent,
            AllCurrent = termsCurrent && dpaCurrent,
        };
    }

    private static bool IsCurrent(
        IReadOnlyDictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance> latest,
        MerchantAgreementDocumentType type,
        string currentVersion) =>
        latest.TryGetValue(type, out var row)
        && string.Equals(row.DocumentVersion, currentVersion, StringComparison.Ordinal);
}
