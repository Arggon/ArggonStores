using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only audit of each ARCA issue/consult attempt for a <see cref="PlatformSubscriptionInvoice"/> (#974 M1).
/// XML bodies must be sanitized before store (strip WSAA Token/Sign; XXE-safe parse; never log full XML).
/// </summary>
public sealed class PlatformSubscriptionInvoiceAttempt : ITenantScoped
{
    private PlatformSubscriptionInvoiceAttempt()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public long AttemptedCbteNro { get; private set; }
    public PlatformSubscriptionInvoiceAttemptOutcome Outcome { get; private set; }
    public string? ArcaRequestXml { get; private set; }
    public string? ArcaResponseXml { get; private set; }
    public string? ConsultResponseXml { get; private set; }
    public string? Notes { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static PlatformSubscriptionInvoiceAttempt Create(
        Guid storeId,
        Guid invoiceId,
        long attemptedCbteNro,
        PlatformSubscriptionInvoiceAttemptOutcome outcome,
        DateTime utcNow,
        string? arcaRequestXml = null,
        string? arcaResponseXml = null,
        string? consultResponseXml = null,
        string? notes = null,
        Guid? id = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (invoiceId == Guid.Empty)
            throw new DomainValidationException("InvoiceId is required.");
        if (attemptedCbteNro <= 0)
            throw new DomainValidationException("AttemptedCbteNro must be positive.");
        return new PlatformSubscriptionInvoiceAttempt
        {
            Id = id ?? Guid.NewGuid(),
            StoreId = storeId,
            InvoiceId = invoiceId,
            AttemptedCbteNro = attemptedCbteNro,
            Outcome = outcome,
            ArcaRequestXml = arcaRequestXml,
            ArcaResponseXml = arcaResponseXml,
            ConsultResponseXml = consultResponseXml,
            Notes = notes,
            CreatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
        };
    }
}
