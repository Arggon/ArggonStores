using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Legal;

public sealed class MerchantAgreementAcceptanceService : IMerchantAgreementAcceptanceService
{
    private readonly IMerchantAgreementAcceptanceRepository _repository;
    private readonly IMerchantAgreementDocumentRepository _documents;
    private readonly IUnitOfWork _unitOfWork;
    private readonly MerchantAgreementOptions _options;
    private readonly TimeProvider _timeProvider;

    public MerchantAgreementAcceptanceService(
        IMerchantAgreementAcceptanceRepository repository,
        IMerchantAgreementDocumentRepository documents,
        IUnitOfWork unitOfWork,
        IOptions<MerchantAgreementOptions> options,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _documents = documents;
        _unitOfWork = unitOfWork;
        _options = options.Value;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public bool IsPublished => _options.Published;

    public async Task<MerchantAgreementCurrentVersionsDto> GetCurrentVersionsAsync(
        string? locale = null,
        CancellationToken cancellationToken = default)
    {
        var loc = ResolveLocale(locale);
        var terms = await RequireDocumentAsync(MerchantAgreementDocumentType.Terms, _options.TermsVersion, loc, cancellationToken);
        var dpa = await RequireDocumentAsync(MerchantAgreementDocumentType.Dpa, _options.DpaVersion, loc, cancellationToken);
        return new MerchantAgreementCurrentVersionsDto
        {
            TermsVersion = _options.TermsVersion,
            DpaVersion = _options.DpaVersion,
            Locale = loc,
            TermsSha256 = terms.Sha256,
            DpaSha256 = dpa.Sha256,
            CheckboxLabelVersion = _options.CheckboxLabelVersion,
            // Release gate (task-release-merchant-agreement-draft-gate): lets Create Store show
            // the closed notice up front instead of failing on submit. Driven by
            // MerchantAgreement:Published, the same switch that gates acceptances.
            SelfSignupOpen = IsPublished,
            TermsDocumentPath = loc == MerchantAgreementDocument.LocaleEn
                ? "docs/en/legal/merchant-agreement.md"
                : "docs/es-AR/legal/acuerdo-con-el-comercio.md",
            DpaDocumentPath = loc == MerchantAgreementDocument.LocaleEn
                ? "docs/en/legal/data-processing-annex.md"
                : "docs/es-AR/legal/anexo-encargado-tratamiento.md",
        };
    }

    public async Task<MerchantAgreementAcceptanceStatusDto> GetStatusAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        return MapStatus(latest);
    }

    public async Task<MerchantAgreementAcceptedDocumentDto?> GetAcceptedTermsDocumentAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        if (!latest.TryGetValue(MerchantAgreementDocumentType.Terms, out var acceptance))
            return null;

        var doc = await _documents.GetAsync(
            MerchantAgreementDocumentType.Terms,
            acceptance.DocumentVersion,
            acceptance.Locale,
            cancellationToken);
        if (doc is null)
            return null;

        // Fail closed: acceptance evidence must still match the published snapshot bytes.
        if (!string.Equals(doc.Sha256, acceptance.DocumentSha256, StringComparison.Ordinal))
            return null;

        return new MerchantAgreementAcceptedDocumentDto
        {
            Version = acceptance.DocumentVersion,
            Locale = acceptance.Locale,
            Sha256 = acceptance.DocumentSha256,
            AcceptedAtUtc = new DateTimeOffset(DateTime.SpecifyKind(acceptance.AcceptedAtUtc, DateTimeKind.Utc)),
            BodyText = doc.BodyText,
        };
    }

    public async Task<bool> HasAcceptedCurrentAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(storeId, cancellationToken);
        return status.AllCurrent;
    }

    public async Task<ErrorOr<MerchantAgreementAcceptanceStatusDto>> AcceptCurrentAsync(
        Guid storeId,
        Guid userId,
        UserRole acceptedByRole,
        AcceptMerchantAgreementDto request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        // Release gate (Legal M1 on #1299): while MerchantAgreement:Published is off (the
        // default) the Terms/DPA are drafts, so nobody may accept them. Checked first, before any
        // read or write: a closed gate never writes a MerchantAgreementAcceptances row.
        if (!IsPublished)
        {
            return Error.Validation(
                MerchantAgreementErrorCodes.AcceptanceClosed,
                "La aceptación del Acuerdo con el Comercio y su Anexo A (DPA) está cerrada: son borradores y no están vigentes.",
                new Dictionary<string, object> { [MerchantAgreementErrorCodes.DetailEnKey] = MerchantAgreementErrorCodes.AcceptanceClosedDetailEn });
        }

        if (!request.AcceptTerms && !request.AcceptDpa)
        {
            return Error.Validation(
                "MerchantAgreement.AcceptanceRequired",
                "Accept the Merchant Agreement and/or the DPA to continue.");
        }

        string loc;
        try
        {
            loc = ResolveLocale(request.Locale);
        }
        catch (DomainValidationException ex)
        {
            return Error.Validation("MerchantAgreement.Locale", ex.Message);
        }

        var latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        // Server clock only — never trust a client-supplied timestamp.
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var inserted = 0;

        if (request.AcceptTerms && !IsCurrent(latest, MerchantAgreementDocumentType.Terms, _options.TermsVersion))
        {
            var doc = await RequireDocumentAsync(MerchantAgreementDocumentType.Terms, _options.TermsVersion, loc, cancellationToken);
            _repository.Add(BuildAcceptance(
                storeId, userId, MerchantAgreementDocumentType.Terms, doc, acceptedByRole, now, ipAddress, userAgent));
            inserted++;
        }

        if (request.AcceptDpa && !IsCurrent(latest, MerchantAgreementDocumentType.Dpa, _options.DpaVersion))
        {
            var doc = await RequireDocumentAsync(MerchantAgreementDocumentType.Dpa, _options.DpaVersion, loc, cancellationToken);
            _repository.Add(BuildAcceptance(
                storeId, userId, MerchantAgreementDocumentType.Dpa, doc, acceptedByRole, now, ipAddress, userAgent));
            inserted++;
        }

        if (inserted == 0)
            return MapStatus(latest);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        latest = await _repository.GetLatestByStoreAsync(storeId, cancellationToken);
        return MapStatus(latest);
    }

    public async Task RecordSignupAcceptancesAsync(
        Guid storeId,
        Guid userId,
        UserRole acceptedByRole,
        string? locale,
        DateTime acceptedAtUtc,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        // Defense in depth: RegisterAsync already refuses while the gate is closed, so this
        // only throws if a future caller skips that check. Fail closed, never record a draft.
        if (!IsPublished)
        {
            throw new InvalidOperationException(
                "Merchant Agreement acceptances are closed (MerchantAgreement:Published is off).");
        }

        var loc = ResolveLocale(locale);
        var terms = await RequireDocumentAsync(MerchantAgreementDocumentType.Terms, _options.TermsVersion, loc, cancellationToken);
        var dpa = await RequireDocumentAsync(MerchantAgreementDocumentType.Dpa, _options.DpaVersion, loc, cancellationToken);
        _repository.Add(BuildAcceptance(
            storeId, userId, MerchantAgreementDocumentType.Terms, terms, acceptedByRole, acceptedAtUtc, ipAddress, userAgent));
        _repository.Add(BuildAcceptance(
            storeId, userId, MerchantAgreementDocumentType.Dpa, dpa, acceptedByRole, acceptedAtUtc, ipAddress, userAgent));
    }

    private MerchantAgreementAcceptance BuildAcceptance(
        Guid storeId,
        Guid userId,
        MerchantAgreementDocumentType type,
        MerchantAgreementDocument doc,
        UserRole role,
        DateTime acceptedAtUtc,
        string? ipAddress,
        string? userAgent) =>
        MerchantAgreementAcceptance.Create(
            storeId,
            userId,
            type,
            doc.Version,
            doc.Sha256,
            doc.Locale,
            role,
            _options.CheckboxLabelVersion,
            acceptedAtUtc,
            ipAddress,
            userAgent);

    private async Task<MerchantAgreementDocument> RequireDocumentAsync(
        MerchantAgreementDocumentType type,
        string version,
        string locale,
        CancellationToken cancellationToken)
    {
        var doc = await _documents.GetAsync(type, version, locale, cancellationToken);
        if (doc is null)
        {
            throw new InvalidOperationException(
                $"Published merchant agreement snapshot missing for {type} {version} ({locale}).");
        }

        return doc;
    }

    private string ResolveLocale(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
            return MerchantAgreementDocument.NormalizeLocale(_options.DefaultLocaleCode);
        return MerchantAgreementDocument.NormalizeLocale(locale);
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
            AcceptedTermsSha256 = terms?.DocumentSha256,
            AcceptedDpaSha256 = dpa?.DocumentSha256,
            AcceptedTermsLocale = terms?.Locale,
            AcceptedDpaLocale = dpa?.Locale,
            TermsAcceptedAtUtc = terms?.AcceptedAtUtc,
            DpaAcceptedAtUtc = dpa?.AcceptedAtUtc,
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
