using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Empty ADR-0012 contract table for Slice 1 (no money writes / no ARCA). Unique AuthorizedPaymentId;
/// filtered Pending index for Data D6 hook half.
/// </summary>
public sealed class SubscriptionInvoiceHook : ITenantScoped
{
    private SubscriptionInvoiceHook()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public string AuthorizedPaymentId { get; private set; } = string.Empty;
    public decimal AmountArs { get; private set; }
    public SubscriptionInvoiceHookStatus Status { get; private set; }
    public Guid? FiscalDocumentId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public string? LastErrorCode { get; private set; }

    public static SubscriptionInvoiceHook CreatePending(
        Guid storeId,
        Guid storeSubscriptionId,
        string authorizedPaymentId,
        decimal amountArs,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(authorizedPaymentId))
            throw new DomainValidationException("AuthorizedPaymentId is required.");
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new SubscriptionInvoiceHook
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            AuthorizedPaymentId = authorizedPaymentId.Trim(),
            AmountArs = amountArs,
            Status = SubscriptionInvoiceHookStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
