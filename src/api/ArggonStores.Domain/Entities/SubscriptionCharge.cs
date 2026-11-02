using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Ledger skeleton for Slice 4 money writes. No money persisted in Slice 1.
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
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
