using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Domain.Entities;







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

    public string Environment { get; private set; } = string.Empty;
    public string ReceiverDocTipo { get; private set; } = string.Empty;
    public string ReceiverDocNro { get; private set; } = string.Empty;
    public string ReceiverName { get; private set; } = string.Empty;
    public string ReceiverIvaCondition { get; private set; } = string.Empty;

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


    public void SnapshotReceptorConditionId(int condicionIvaReceptorId)
    {
        if (condicionIvaReceptorId <= 0)
            throw new DomainValidationException("CondicionIvaReceptorId must be positive.");
        CondicionIvaReceptorId = condicionIvaReceptorId;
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


    public void RecordCredit(decimal amountArs, DateTime utcNow)
    {
        AssertCanIssueCredit(amountArs);
        CreditedAmountArs += amountArs;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }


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
