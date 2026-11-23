using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;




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

    public bool RefundPending { get; private set; }

    public bool NcPending { get; private set; }

    public decimal? Gmv90Ars { get; private set; }

    public DateOnly? WindowStart { get; private set; }

    public DateOnly? WindowEnd { get; private set; }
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


    public static SubscriptionCharge CreateApproved(
        Guid storeId,
        Guid storeSubscriptionId,
        Guid planId,
        decimal amountArs,
        string providerPaymentId,
        DateTime utcNow,
        bool refundPending = false,
        decimal? gmv90Ars = null,
        DateOnly? windowStart = null,
        DateOnly? windowEnd = null)
    {
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");
        if (string.IsNullOrWhiteSpace(providerPaymentId))
            throw new DomainValidationException("ProviderPaymentId is required.");
        if (gmv90Ars is < 0)
            throw new DomainValidationException("Gmv90Ars cannot be negative.");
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
            Gmv90Ars = gmv90Ars,
            WindowStart = windowStart,
            WindowEnd = windowEnd,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }


    public void MarkRefundPending(DateTime utcNow)
    {
        if (!string.Equals(Status, "Approved", StringComparison.Ordinal))
            throw new DomainValidationException("Only Approved charges can be marked refund-pending.");
        if (RefundPending)
            return;
        RefundPending = true;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }


    public void ClearRefundPending(DateTime utcNow)
    {
        if (!RefundPending)
            return;
        RefundPending = false;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }


    public void MarkNcPending(DateTime utcNow)
    {
        if (NcPending)
            return;
        NcPending = true;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }


    public void ClearNcPending(DateTime utcNow)
    {
        if (!NcPending)
            return;
        NcPending = false;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
