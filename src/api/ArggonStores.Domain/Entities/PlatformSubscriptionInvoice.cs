using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Platform Factura C for a verified subscription charge (design-974 §9.1).
/// On WSFE result R, set <see cref="Status"/> = Rejected and null <see cref="CbteNro"/> so the ARCA number is free.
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
    public PlatformSubscriptionInvoiceStatus Status { get; private set; }
    /// <summary>Snapshot of issuer IssuingMode at create.</summary>
    public string IssuingMode { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public bool LegalHold { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }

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
        };
    }

    /// <summary>Allocate / persist ARCA number before FECAESolicitar (design-974 §5.1).</summary>
    public void AssignNumber(int cbteTipo, int ptoVta, long cbteNro, DateTime utcNow)
    {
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

    /// <summary>WSFE result R: release number so the next allocate can reuse last+1.</summary>
    public void MarkRejected(string? arcaResultCode, string? observations, DateTime utcNow)
    {
        Status = PlatformSubscriptionInvoiceStatus.Rejected;
        CbteNro = null;
        ArcaResultCode = arcaResultCode;
        Observations = observations;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public void MarkAuthorized(
        string cae,
        DateOnly caeFchVto,
        DateOnly cbteFch,
        string? qrJson,
        string? qrUrl,
        DateTime utcNow)
    {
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
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
