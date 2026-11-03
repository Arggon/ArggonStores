using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Subscription money ledger. Slice 3b writes approved / refund-pending charges.
/// </summary>
public sealed class SubscriptionCharge : ITenantScoped
{
    private SubscriptionCharge()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public Guid PlanId { get; private set; }
    public decimal AmountArs { get; private set; }
    public string Currency { get; private set; } = "ARS";
    public string? ProviderPaymentId { get; private set; }
    public string Status { get; private set; } = "Pending";
    /// <summary>Late success on Cancelled: fee recorded for refund workflow (Data: NOT NULL DEFAULT false).</summary>
    public bool RefundPending { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static SubscriptionCharge CreateSkeleton(
        Guid storeId,
        Guid storeSubscriptionId,
        Guid planId,
        decimal amountArs,
        DateTime utcNow)
    {
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new SubscriptionCharge
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            PlanId = planId,
            AmountArs = amountArs,
            Currency = "ARS",
            Status = "Pending",
            RefundPending = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>Verified MP authorized payment ledger row (Slice 3b).</summary>
    public static SubscriptionCharge CreateApproved(
        Guid storeId,
        Guid storeSubscriptionId,
        Guid planId,
        decimal amountArs,
        string providerPaymentId,
        DateTime utcNow,
        bool refundPending = false)
    {
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");
        if (string.IsNullOrWhiteSpace(providerPaymentId))
            throw new DomainValidationException("ProviderPaymentId is required.");
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new SubscriptionCharge
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            PlanId = planId,
            AmountArs = amountArs,
            Currency = "ARS",
            ProviderPaymentId = providerPaymentId.Trim(),
            Status = "Approved",
            RefundPending = refundPending,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>#745 arrepentimiento: flag approved charges for refund workflow.</summary>
    public void MarkRefundPending(DateTime utcNow)
    {
        if (!string.Equals(Status, "Approved", StringComparison.Ordinal))
            throw new DomainValidationException("Only Approved charges can be marked refund-pending.");
        if (RefundPending)
            return;
        RefundPending = true;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
