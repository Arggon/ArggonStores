using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Fiscal;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only audit of each ARCA issue/consult attempt for a <see cref="PlatformSubscriptionCreditNote"/> (#974 Architect M6c).
/// Same AttemptKey / Outcome / ReasonCode rules as <see cref="PlatformSubscriptionInvoiceAttempt"/>.
/// </summary>
public sealed class PlatformSubscriptionCreditNoteAttempt : ITenantScoped
{
    public const int AttemptKeyMaxLength = 128;

    private PlatformSubscriptionCreditNoteAttempt()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid CreditNoteId { get; private set; }
    public string AttemptKey { get; private set; } = string.Empty;
    public long AttemptedCbteNro { get; private set; }
    public PlatformSubscriptionInvoiceAttemptOutcome Outcome { get; private set; }
    public PlatformSubscriptionInvoiceAttemptReason ReasonCode { get; private set; }
    public string? ArcaRequestXml { get; private set; }
    public string? ArcaResponseXml { get; private set; }
    public string? ConsultResponseXml { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }
    public bool LegalHold { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static PlatformSubscriptionCreditNoteAttempt Create(
        Guid storeId,
        Guid creditNoteId,
        string attemptKey,
        long attemptedCbteNro,
        PlatformSubscriptionInvoiceAttemptOutcome outcome,
        PlatformSubscriptionInvoiceAttemptReason reasonCode,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime utcNow,
        string? arcaRequestXml = null,
        string? arcaResponseXml = null,
        string? consultResponseXml = null,
        bool legalHold = false,
        Guid? id = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (creditNoteId == Guid.Empty)
            throw new DomainValidationException("CreditNoteId is required.");
        if (string.IsNullOrWhiteSpace(attemptKey))
            throw new DomainValidationException("AttemptKey is required.");
        var key = attemptKey.Trim();
        if (key.Length > AttemptKeyMaxLength)
            throw new DomainValidationException($"AttemptKey must be at most {AttemptKeyMaxLength} characters.");
        if (attemptedCbteNro <= 0)
            throw new DomainValidationException("AttemptedCbteNro must be positive.");
        if (!Enum.IsDefined(outcome))
            throw new DomainValidationException("Outcome is invalid.");
        if (!Enum.IsDefined(reasonCode))
            throw new DomainValidationException("ReasonCode is invalid.");
        FiscalArchiveGuards.ValidateRetainUntilFormula(fiscalYearEnd, retainUntil, fiscalArchiveYears: 10);

        return new PlatformSubscriptionCreditNoteAttempt
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = storeId,
            CreditNoteId = creditNoteId,
            AttemptKey = key,
            AttemptedCbteNro = attemptedCbteNro,
            Outcome = outcome,
            ReasonCode = reasonCode,
            ArcaRequestXml = SanitizeXmlOrNull(arcaRequestXml),
            ArcaResponseXml = SanitizeXmlOrNull(arcaResponseXml),
            ConsultResponseXml = SanitizeXmlOrNull(consultResponseXml),
            FiscalYearEnd = fiscalYearEnd,
            RetainUntil = retainUntil,
            LegalHold = legalHold,
            CreatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
        };
    }

    public static string BuildAttemptKey(long attemptedCbteNro, string kind, int seq) =>
        PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(attemptedCbteNro, kind, seq);

    private static string? SanitizeXmlOrNull(string? xml) =>
        ArcaXmlSanitizer.TrySanitizeForStore(xml, out var sanitized)
            ? sanitized
            : null;
}
