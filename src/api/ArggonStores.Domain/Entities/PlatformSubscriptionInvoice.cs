using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Platform Factura C for a verified subscription charge (design-974 §9.1; #974 Unknown).
/// Clear ARCA result R and consult never-received: <see cref="MarkRejected"/> nulls <see cref="CbteNro"/> (gap-free A5 / Gonzalo M1).
/// WSFE timeout / ambiguous: <see cref="MarkUnknown"/> keeps <see cref="CbteNro"/> reserved until FECompConsultar;
/// Authorized at ARCA → adopt CAE; never-received → Rejected + release number + re-issue; consult fail → stay Unknown.
/// </summary>
public sealed class PlatformSubscriptionInvoice : ITenantScoped
{
    private PlatformSubscriptionInvoice()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public Guid SubscriptionChargeId { get; private set; }
    public Guid SubscriptionInvoiceHookId { get; private set; }
    public string AuthorizedPaymentId { get; private set; } = string.Empty;
    public Guid IssuerId { get; private set; }
    /// <summary>Snapshot of issuer Environment at create (part of ARCA unique).</summary>
    public string Environment { get; private set; } = string.Empty;
    public string ReceiverDocTipo { get; private set; } = string.Empty;
    public string ReceiverDocNro { get; private set; } = string.Empty;
    public string ReceiverName { get; private set; } = string.Empty;
    public string ReceiverIvaCondition { get; private set; } = string.Empty;
    /// <summary>ARCA CondicionIVAReceptorId snapshotted at park/issue (manual Comprobantes en línea + automated).</summary>
    public int? CondicionIvaReceptorId { get; private set; }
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
    /// <summary>ARCA request XML/body retained for fiscal keep-set (design-1003 / Legal MUST).</summary>
    public string? ArcaRequestXml { get; private set; }
    /// <summary>ARCA response XML/body retained for fiscal keep-set (design-1003 / Legal MUST).</summary>
    public string? ArcaResponseXml { get; private set; }
    /// <summary>UTC of last FECompConsultar used to resolve <see cref="PlatformSubscriptionInvoiceStatus.Unknown"/>.</summary>
    public DateTime? LastConsultedAt { get; private set; }
    /// <summary>FECompConsultar response XML/body retained for audit / Unknown resolution.</summary>
    public string? LastConsultResponseXml { get; private set; }
    public PlatformSubscriptionInvoiceStatus Status { get; private set; }
    /// <summary>Snapshot of issuer IssuingMode at create.</summary>
    public string IssuingMode { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public bool LegalHold { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }
    /// <summary>Sum of non-Rejected credit notes (Unknown still counts; durable remaining-balance hook).</summary>
    public decimal CreditedAmountArs { get; private set; }

    public decimal RemainingBalanceArs => AmountArs - CreditedAmountArs;

    public static PlatformSubscriptionInvoice CreatePending(
        Guid storeId,
        Guid storeSubscriptionId,
        Guid subscriptionChargeId,
        Guid subscriptionInvoiceHookId,
        string authorizedPaymentId,
        Guid issuerId,
        string environment,
        string receiverDocTipo,
        string receiverDocNro,
        string receiverName,
        string receiverIvaCondition,
        decimal amountArs,
        string issuingMode,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime utcNow,
        PlatformSubscriptionInvoiceStatus status = PlatformSubscriptionInvoiceStatus.PendingManual,
        Guid? id = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (storeSubscriptionId == Guid.Empty)
            throw new DomainValidationException("StoreSubscriptionId is required.");
        if (subscriptionChargeId == Guid.Empty)
            throw new DomainValidationException("SubscriptionChargeId is required.");
        if (subscriptionInvoiceHookId == Guid.Empty)
            throw new DomainValidationException("SubscriptionInvoiceHookId is required.");
        if (issuerId == Guid.Empty)
            throw new DomainValidationException("IssuerId is required.");
        if (string.IsNullOrWhiteSpace(authorizedPaymentId))
            throw new DomainValidationException("AuthorizedPaymentId is required.");
        if (string.IsNullOrWhiteSpace(environment))
            throw new DomainValidationException("Environment is required.");
        if (string.IsNullOrWhiteSpace(issuingMode))
            throw new DomainValidationException("IssuingMode is required.");
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");
        if (status is PlatformSubscriptionInvoiceStatus.Requesting
            or PlatformSubscriptionInvoiceStatus.Authorized
            or PlatformSubscriptionInvoiceStatus.Unknown)
            throw new DomainValidationException("CreatePending cannot start in a numbered ARCA status.");
        FiscalArchiveGuards.ValidateRetainUntilFormula(fiscalYearEnd, retainUntil, fiscalArchiveYears: 10);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new PlatformSubscriptionInvoice
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            SubscriptionChargeId = subscriptionChargeId,
            SubscriptionInvoiceHookId = subscriptionInvoiceHookId,
            AuthorizedPaymentId = authorizedPaymentId.Trim(),
            IssuerId = issuerId,
            Environment = environment.Trim(),
            ReceiverDocTipo = receiverDocTipo.Trim(),
            ReceiverDocNro = receiverDocNro.Trim(),
            ReceiverName = receiverName.Trim(),
            ReceiverIvaCondition = receiverIvaCondition.Trim(),
            AmountArs = amountArs,
            Currency = "ARS",
            Status = status,
            IssuingMode = issuingMode.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
            LegalHold = false,
            FiscalYearEnd = fiscalYearEnd,
            RetainUntil = retainUntil,
            CreditedAmountArs = 0m,
        };
    }

    /// <summary>Persists the numeric ARCA receptor IVA condition so ops can pick it in Comprobantes en línea.</summary>
    public void SnapshotReceptorConditionId(int condicionIvaReceptorId)
    {
        if (condicionIvaReceptorId <= 0)
            throw new DomainValidationException("CondicionIvaReceptorId must be positive.");
        CondicionIvaReceptorId = condicionIvaReceptorId;
    }

    /// <summary>Allocate / persist ARCA number before FECAESolicitar (design-974 §5.1).</summary>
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

    /// <summary>WSFE timeout / ambiguous result: keep CbteNro reserved until FECompConsultar resolves.</summary>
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

    /// <summary>Record FECompConsultar before resolving Unknown → Authorized or Rejected.</summary>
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

    /// <summary>
    /// Reject and release <see cref="CbteNro"/> (gap-free A5 / Gonzalo M1).
    /// Clear ARCA R from Requesting, or consult never-received from Unknown (after FECompConsultar).
    /// </summary>
    public void MarkRejected(
        string? arcaResultCode,
        string? observations,
        DateTime utcNow)
    {
        if (Status == PlatformSubscriptionInvoiceStatus.Authorized)
            throw new DomainValidationException("Authorized invoices are immutable; cannot reject.");
        if (Status == PlatformSubscriptionInvoiceStatus.Unknown && LastConsultedAt is null)
            throw new DomainValidationException("Unknown → Rejected requires FECompConsultar to be recorded first.");

        Status = PlatformSubscriptionInvoiceStatus.Rejected;
        CbteNro = null;
        ArcaResultCode = arcaResultCode;
        Observations = observations;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public void AssertCanIssueCredit(decimal amountArs)
    {
        if (amountArs <= 0)
            throw new DomainValidationException("Credit amount must be positive.");
        if (Status != PlatformSubscriptionInvoiceStatus.Authorized)
            throw new DomainValidationException("Credit notes require an Authorized invoice.");
        if (amountArs > RemainingBalanceArs)
            throw new DomainValidationException(
                $"Credit amount {amountArs} exceeds remaining balance {RemainingBalanceArs}.");
    }

    /// <summary>Durable remaining-balance hook when a non-rejected credit note is issued.</summary>
    public void RecordCredit(decimal amountArs, DateTime utcNow)
    {
        AssertCanIssueCredit(amountArs);
        CreditedAmountArs += amountArs;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    /// <summary>In-memory authorize transition. Persist via DEFINER helper (column UPDATE revoked for app).</summary>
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
            throw new DomainValidationException("Invoice is already Authorized; CAE/QR are immutable.");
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

    public void AttachArcaRequestXml(string? arcaRequestXml, DateTime utcNow)
    {
        if (Status == PlatformSubscriptionInvoiceStatus.Authorized)
            throw new DomainValidationException("Cannot change ARCA payloads after Authorized.");
        ArcaRequestXml = ArcaXmlSanitizer.SanitizeForStore(arcaRequestXml);
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
