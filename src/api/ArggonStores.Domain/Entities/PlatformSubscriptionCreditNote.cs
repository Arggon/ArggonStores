using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Platform Nota de crédito C linked to an original Factura C (design-974 §9.2; #974 Unknown).
/// Same Unknown / consult / never-received-releases-CbteNro rules as invoices (Gonzalo M1).
/// </summary>
public sealed class PlatformSubscriptionCreditNote : ITenantScoped
{
    private PlatformSubscriptionCreditNote()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid OriginalInvoiceId { get; private set; }
    public Guid IssuerId { get; private set; }
    public string Environment { get; private set; } = string.Empty;
    public PlatformSubscriptionCreditNoteReason Reason { get; private set; }
    public string? ExternalRefundId { get; private set; }
    public int? CbteTipo { get; private set; }
    public int? PtoVta { get; private set; }
    public long? CbteNro { get; private set; }
    public DateOnly? CbteFch { get; private set; }
    public decimal AmountArs { get; private set; }
    public string Currency { get; private set; } = "ARS";
    public string? Cae { get; private set; }
    public DateOnly? CaeFchVto { get; private set; }
    public string? QrJson { get; private set; }
    public string? QrUrl { get; private set; }
    public string? PdfBlobUri { get; private set; }
    public string? ArcaResultCode { get; private set; }
    public string? Observations { get; private set; }
    public string? ArcaRequestXml { get; private set; }
    public string? ArcaResponseXml { get; private set; }
    public DateTime? LastConsultedAt { get; private set; }
    public string? LastConsultResponseXml { get; private set; }
    public PlatformSubscriptionInvoiceStatus Status { get; private set; }
    public string IssuingMode { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public bool LegalHold { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }

    public static PlatformSubscriptionCreditNote CreatePending(
        Guid storeId,
        Guid originalInvoiceId,
        Guid issuerId,
        string environment,
        PlatformSubscriptionCreditNoteReason reason,
        decimal amountArs,
        string issuingMode,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime utcNow,
        string? externalRefundId = null,
        PlatformSubscriptionInvoiceStatus status = PlatformSubscriptionInvoiceStatus.PendingManual,
        Guid? id = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (originalInvoiceId == Guid.Empty)
            throw new DomainValidationException("OriginalInvoiceId is required.");
        if (issuerId == Guid.Empty)
            throw new DomainValidationException("IssuerId is required.");
        if (string.IsNullOrWhiteSpace(environment))
            throw new DomainValidationException("Environment is required.");
        if (string.IsNullOrWhiteSpace(issuingMode))
            throw new DomainValidationException("IssuingMode is required.");
        if (amountArs <= 0)
            throw new DomainValidationException("AmountArs must be positive.");
        if (status is PlatformSubscriptionInvoiceStatus.Requesting
            or PlatformSubscriptionInvoiceStatus.Authorized
            or PlatformSubscriptionInvoiceStatus.Unknown)
            throw new DomainValidationException("CreatePending cannot start in a numbered ARCA status.");
        FiscalArchiveGuards.ValidateRetainUntilFormula(fiscalYearEnd, retainUntil, fiscalArchiveYears: 10);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new PlatformSubscriptionCreditNote
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = storeId,
            OriginalInvoiceId = originalInvoiceId,
            IssuerId = issuerId,
            Environment = environment.Trim(),
            Reason = reason,
            ExternalRefundId = string.IsNullOrWhiteSpace(externalRefundId) ? null : externalRefundId.Trim(),
            AmountArs = amountArs,
            Currency = "ARS",
            Status = status,
            IssuingMode = issuingMode.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
            LegalHold = false,
            FiscalYearEnd = fiscalYearEnd,
            RetainUntil = retainUntil,
        };
    }

    public void AssignNumber(int cbteTipo, int ptoVta, long cbteNro, DateTime utcNow)
    {
        if (Status is PlatformSubscriptionInvoiceStatus.Authorized or PlatformSubscriptionInvoiceStatus.Unknown)
            throw new DomainValidationException("Cannot reassign CbteNro after Authorized or Unknown.");
        if (cbteTipo <= 0)
            throw new DomainValidationException("CbteTipo must be positive.");
        if (ptoVta <= 0)
            throw new DomainValidationException("PtoVta must be positive.");
        if (cbteNro <= 0)
            throw new DomainValidationException("CbteNro must be positive.");
        CbteTipo = cbteTipo;
        PtoVta = ptoVta;
        CbteNro = cbteNro;
        Status = PlatformSubscriptionInvoiceStatus.Requesting;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public void MarkUnknown(string? observations, DateTime utcNow)
    {
        if (Status != PlatformSubscriptionInvoiceStatus.Requesting)
            throw new DomainValidationException("Unknown is only allowed from Requesting.");
        if (CbteNro is null)
            throw new DomainValidationException("Unknown requires CbteNro to stay reserved.");
        Status = PlatformSubscriptionInvoiceStatus.Unknown;
        Observations = observations;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public void RecordFeCompConsultar(string? consultResponseXml, DateTime utcNow)
    {
        if (Status is not (PlatformSubscriptionInvoiceStatus.Unknown or PlatformSubscriptionInvoiceStatus.Requesting))
            throw new DomainValidationException("FECompConsultar recording is only for Unknown or Requesting.");
        if (CbteNro is null)
            throw new DomainValidationException("FECompConsultar requires CbteNro.");
        LastConsultedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        // Security P3 / Reviewer L3: malformed/DTD/truncated bodies must not crash reconcile —
        // keep the previous good LastConsultResponseXml (never overwrite with null).
        if (ArcaXmlSanitizer.TrySanitizeForStore(consultResponseXml, out var sanitized))
            LastConsultResponseXml = sanitized;
        UpdatedAt = LastConsultedAt.Value;
    }

    public void MarkRejected(
        string? arcaResultCode,
        string? observations,
        DateTime utcNow)
    {
        if (Status == PlatformSubscriptionInvoiceStatus.Authorized)
            throw new DomainValidationException("Authorized credit notes are immutable; cannot reject.");
        if (Status == PlatformSubscriptionInvoiceStatus.Unknown && LastConsultedAt is null)
            throw new DomainValidationException("Unknown → Rejected requires FECompConsultar to be recorded first.");

        Status = PlatformSubscriptionInvoiceStatus.Rejected;
        CbteNro = null;
        ArcaResultCode = arcaResultCode;
        Observations = observations;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    /// <summary>In-memory authorize. Persist via DEFINER helper (fiscal columns UPDATE-revoked for app).</summary>
    public void MarkAuthorized(
        string cae,
        DateOnly caeFchVto,
        DateOnly cbteFch,
        string? qrJson,
        string? qrUrl,
        DateTime utcNow,
        string? pdfBlobUri = null,
        string? arcaRequestXml = null,
        string? arcaResponseXml = null,
        string? arcaResultCode = null,
        string? observations = null)
    {
        if (Status == PlatformSubscriptionInvoiceStatus.Authorized)
            throw new DomainValidationException("Credit note is already Authorized; CAE/QR are immutable.");
        if (Status is PlatformSubscriptionInvoiceStatus.Rejected or PlatformSubscriptionInvoiceStatus.Failed)
            throw new DomainValidationException($"Cannot authorize from status {Status}.");
        if (Status == PlatformSubscriptionInvoiceStatus.Unknown && LastConsultedAt is null)
            throw new DomainValidationException("Unknown → Authorized requires FECompConsultar to be recorded first.");
        if (string.IsNullOrWhiteSpace(cae))
            throw new DomainValidationException("Cae is required.");
        if (CbteNro is null)
            throw new DomainValidationException("CbteNro is required before Authorized.");
        Status = PlatformSubscriptionInvoiceStatus.Authorized;
        Cae = cae.Trim();
        CaeFchVto = caeFchVto;
        CbteFch = cbteFch;
        QrJson = qrJson;
        QrUrl = qrUrl;
        PdfBlobUri = pdfBlobUri;
        ArcaRequestXml = ArcaXmlSanitizer.SanitizeForStore(arcaRequestXml);
        ArcaResponseXml = ArcaXmlSanitizer.SanitizeForStore(arcaResponseXml);
        ArcaResultCode = arcaResultCode;
        Observations = observations;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
