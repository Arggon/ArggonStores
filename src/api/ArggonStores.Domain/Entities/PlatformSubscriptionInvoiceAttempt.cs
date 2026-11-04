using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Fiscal;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only audit of each ARCA issue/consult attempt for a <see cref="PlatformSubscriptionInvoice"/> (#974 M1).
/// <para>
/// Idempotency: <see cref="AttemptKey"/> is unique per invoice and is <b>not</b> the MercadoPago
/// <c>X-Idempotency-Key</c> used by #1168 preapproval PUTs — writers insert with
/// <c>ON CONFLICT DO NOTHING</c> (never catch 23505).
/// </para>
/// XML bodies are sanitized on create (strip WSAA Token/Sign; XXE-safe parse).
/// Retention: <see cref="RetainUntil"/> = invoice FiscalYearEnd + 10y; purge only via DEFINER helper when flags allow.
/// </summary>
public sealed class PlatformSubscriptionInvoiceAttempt : ITenantScoped
{
    public const int AttemptKeyMaxLength = 128;

    private PlatformSubscriptionInvoiceAttempt()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid InvoiceId { get; private set; }
    /// <summary>Stable idempotency key within the invoice (e.g. <c>{cbteNro}:issue:1</c>).</summary>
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

    public static PlatformSubscriptionInvoiceAttempt Create(
        Guid storeId,
        Guid invoiceId,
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
        if (invoiceId == Guid.Empty)
            throw new DomainValidationException("InvoiceId is required.");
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

        return new PlatformSubscriptionInvoiceAttempt
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = storeId,
            InvoiceId = invoiceId,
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

    /// <summary>
    /// Builds a deterministic attempt key separate from #1168's MP idempotency key.
    /// Format: <c>{cbteNro}:{kind}:{seq}</c> (kind = issue|consult).
    /// </summary>
    public static string BuildAttemptKey(long attemptedCbteNro, string kind, int seq)
    {
        if (attemptedCbteNro <= 0)
            throw new DomainValidationException("AttemptedCbteNro must be positive.");
        if (string.IsNullOrWhiteSpace(kind))
            throw new DomainValidationException("kind is required.");
        if (seq < 1)
            throw new DomainValidationException("seq must be >= 1.");
        var normalized = kind.Trim().ToLowerInvariant();
        if (normalized is not ("issue" or "consult"))
            throw new DomainValidationException("kind must be 'issue' or 'consult'.");
        return $"{attemptedCbteNro}:{normalized}:{seq}";
    }

    /// <summary>
    /// Persist-safe sanitize: malformed/DTD/oversized → null (Reviewer L-c). Residual Token/Sign still throws.
    /// </summary>
    private static string? SanitizeXmlOrNull(string? xml) =>
        ArcaXmlSanitizer.TrySanitizeForStore(xml, out var sanitized)
            ? sanitized
            : null;
}
