using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// One subscription row per store (unique StoreId). Slice 1: Trial factory + AwaitingPaymentMethod
/// AccessMode transitions. Never flip <see cref="Store.IsActive"/> for billing.
/// </summary>
public sealed class StoreSubscription : ITenantScoped
{
    private StoreSubscription()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid PlanId { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public SubscriptionAccessMode? AccessMode { get; private set; }
    public DateTime TrialStartedAt { get; private set; }
    public DateTime TrialEndsAt { get; private set; }
    public DateTime? CurrentPeriodStart { get; private set; }
    public DateTime? CurrentPeriodEnd { get; private set; }
    public string? MpPreapprovalId { get; private set; }
    public string? MpPayerId { get; private set; }
    public string? MpCardIdLast4 { get; private set; }
    public string ExternalReference { get; private set; } = string.Empty;
    public DateTime? GraceStartedAt { get; private set; }
    public DateTime? ReadOnlySince { get; private set; }
    public DateTime? SuspendedSince { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public string? CancelReason { get; private set; }
    public decimal? VolumeSnapshotArs { get; private set; }
    public DateTime? VolumePeriodStart { get; private set; }
    public DateTime? VolumePeriodEnd { get; private set; }
    public Guid? SuggestedPlanId { get; private set; }
    public Guid? PendingPlanId { get; private set; }
    public DateTime? BandNoticeSentAt { get; private set; }
    public DateTime? BandChangeEffectiveAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static StoreSubscription CreateTrial(Guid storeId, DateTime nowUtc, Guid b0PlanId)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (b0PlanId == Guid.Empty)
            throw new DomainValidationException("B0 PlanId is required.");
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new DomainValidationException("nowUtc must be DateTimeKind.Utc.");

        var started = nowUtc;
        return new StoreSubscription
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            PlanId = b0PlanId,
            Status = SubscriptionStatus.Trial,
            AccessMode = null,
            TrialStartedAt = started,
            TrialEndsAt = started.AddMonths(3),
            ExternalReference = $"store:{storeId}",
            CreatedAt = started,
            UpdatedAt = started,
        };
    }

    /// <summary>
    /// Trial ended without a payment method. Pins <see cref="GraceStartedAt"/> to
    /// <see cref="TrialEndsAt"/> (Reviewer carry-over), not <paramref name="nowUtc"/>.
    /// </summary>
    public void EnterAwaitingPaymentMethodEndOfTrial(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.Trial)
            throw new DomainValidationException("Only Trial can enter end-of-trial AwaitingPaymentMethod.");

        Status = SubscriptionStatus.AwaitingPaymentMethod;
        AccessMode = SubscriptionAccessMode.EndOfTrialGrace;
        GraceStartedAt = TrialEndsAt;
        Touch(nowUtc);
    }

    /// <summary>
    /// Re-subscribe / Suspended catch-up path: BillingOnly, no GraceDays full-access clock.
    /// ADR-0011 allowlist: only from Suspended or Cancelled.
    /// </summary>
    public void EnterAwaitingPaymentMethodBillingOnly(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status is not (SubscriptionStatus.Suspended or SubscriptionStatus.Cancelled))
            throw new DomainValidationException(
                "BillingOnly AwaitingPaymentMethod is only allowed from Suspended or Cancelled.");

        Status = SubscriptionStatus.AwaitingPaymentMethod;
        AccessMode = SubscriptionAccessMode.BillingOnly;
        Touch(nowUtc);
    }

    /// <summary>
    /// Clears AccessMode when leaving AwaitingPaymentMethod (e.g. verified charge → Active).
    /// Slice 1 exposes the method; paid-cycle apply lands in a later slice.
    /// </summary>
    public void TransitionToActiveClearingAccessMode(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.AwaitingPaymentMethod)
            throw new DomainValidationException("Only AwaitingPaymentMethod can transition to Active in this path.");

        // Leave Awaiting first so AccessMode=null never pairs with Status=Awaiting (DB CHECK).
        Status = SubscriptionStatus.Active;
        ClearAccessModeOnLeaveAwaiting();
        Touch(nowUtc);
    }

    /// <summary>
    /// Clears AccessMode after Status has left AwaitingPaymentMethod (in-memory CHECK invariant).
    /// Private so callers cannot null AccessMode while still Awaiting (Security / DB CHECK).
    /// </summary>
    private void ClearAccessModeOnLeaveAwaiting()
    {
        AccessMode = null;
    }

    public void SetAccessMode(SubscriptionAccessMode mode)
    {
        if (Status != SubscriptionStatus.AwaitingPaymentMethod)
            throw new DomainValidationException("AccessMode can only be set when Status is AwaitingPaymentMethod.");
        AccessMode = mode;
    }

    private void Touch(DateTime nowUtc) => UpdatedAt = nowUtc;

    private static void EnsureUtc(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new DomainValidationException("Timestamp must be DateTimeKind.Utc.");
    }
}
