using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// One subscription row per store (unique StoreId). Slice 1: Trial factory + AwaitingPaymentMethod
/// AccessMode transitions. Slice 4: end-of-trial / PastDue gap clocks (ReadOnly / Suspended /
/// retention). Never flip <see cref="Store.IsActive"/> for billing.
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
    /// <summary>
    /// Durable grace-path discriminant (EndOfTrial vs PastDue). Set when grace starts;
    /// kept through ReadOnly / Suspended / retention; cleared on Active. Never infer at
    /// runtime from timestamps — migration backfill is the only historical inference.
    /// </summary>
    public SubscriptionGraceKind? GraceKind { get; private set; }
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
    public StoreSubscriptionEvent EnterAwaitingPaymentMethodEndOfTrial(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.Trial)
            throw new DomainValidationException("Only Trial can enter end-of-trial AwaitingPaymentMethod.");

        var from = Status;
        Status = SubscriptionStatus.AwaitingPaymentMethod;
        AccessMode = SubscriptionAccessMode.EndOfTrialGrace;
        GraceStartedAt = TrialEndsAt;
        GraceKind = SubscriptionGraceKind.EndOfTrial;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.TrialEndedAwaiting,
            nowUtc);
    }

    /// <summary>
    /// Paid-cycle first decline / recycling entry (PD2). Pins
    /// <see cref="GraceStartedAt"/> and sets <see cref="GraceKind"/> to PastDue.
    /// GraceKind is kept through later ReadOnly / Suspended / retention.
    /// </summary>
    public StoreSubscriptionEvent EnterPastDue(DateTime graceStartedAt, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        EnsureUtc(graceStartedAt);
        if (Status != SubscriptionStatus.Active)
            throw new DomainValidationException("Only Active can enter PastDue.");

        var from = Status;
        Status = SubscriptionStatus.PastDue;
        AccessMode = null;
        GraceStartedAt = graceStartedAt;
        GraceKind = SubscriptionGraceKind.PastDue;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.EnteredPastDue,
            nowUtc);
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
        GraceKind = null;
        Touch(nowUtc);
    }

    /// <summary>
    /// Gap clock: EndOfTrialGrace AwaitingPaymentMethod or PastDue → ReadOnly.
    /// Clears AccessMode (CK_StoreSubscriptions_AccessMode). Sets <see cref="ReadOnlySince"/> once.
    /// </summary>
    public StoreSubscriptionEvent EnterReadOnly(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status == SubscriptionStatus.AwaitingPaymentMethod)
        {
            if (AccessMode != SubscriptionAccessMode.EndOfTrialGrace)
                throw new DomainValidationException(
                    "Only EndOfTrialGrace AwaitingPaymentMethod can enter ReadOnly via the gap clock.");
        }
        else if (Status != SubscriptionStatus.PastDue)
        {
            throw new DomainValidationException(
                "Only EndOfTrialGrace AwaitingPaymentMethod or PastDue can enter ReadOnly via the gap clock.");
        }

        var from = Status;
        // Leave Awaiting before clearing AccessMode so the in-memory CHECK invariant holds.
        Status = SubscriptionStatus.ReadOnly;
        ClearAccessModeOnLeaveAwaiting();
        ReadOnlySince ??= nowUtc;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.EnteredReadOnly,
            nowUtc);
    }

    /// <summary>
    /// Gap clock: ReadOnly → Suspended. Sets <see cref="SuspendedSince"/> once.
    /// Never flips <see cref="Store.IsActive"/>.
    /// </summary>
    public StoreSubscriptionEvent EnterSuspended(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.ReadOnly)
            throw new DomainValidationException("Only ReadOnly can enter Suspended via the gap clock.");

        var from = Status;
        Status = SubscriptionStatus.Suspended;
        SuspendedSince ??= nowUtc;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.EnteredSuspended,
            nowUtc);
    }

    /// <summary>
    /// Gap clock day-90: Suspended → Cancelled with <see cref="SubscriptionCancelReasons.RetentionElapsed"/>.
    /// Starts retention / purge eligibility (#1003); does not flip <see cref="Store.IsActive"/>.
    /// </summary>
    public StoreSubscriptionEvent StartRetention(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.Suspended)
            throw new DomainValidationException("Only Suspended can start retention via the gap clock.");

        var from = Status;
        Status = SubscriptionStatus.Cancelled;
        CancelledAt ??= nowUtc;
        CancelReason = SubscriptionCancelReasons.RetentionElapsed;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.RetentionStarted,
            nowUtc);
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

    /// <summary>
    /// Persist the platform MP preapproval id returned from hosted create (#973 Slice 3a).
    /// Idempotent when the same id is already linked; rejects a different id.
    /// </summary>
    public void LinkMpPreapproval(string preapprovalId, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (string.IsNullOrWhiteSpace(preapprovalId))
            throw new DomainValidationException("MpPreapprovalId is required.");
        var trimmed = preapprovalId.Trim();
        if (MpPreapprovalId is { } existing)
        {
            if (!string.Equals(existing, trimmed, StringComparison.Ordinal))
                throw new DomainValidationException("Store already has a different MpPreapprovalId linked.");
            return;
        }

        MpPreapprovalId = trimmed;
        Touch(nowUtc);
    }

    private void Touch(DateTime nowUtc) => UpdatedAt = nowUtc;

    private static void EnsureUtc(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new DomainValidationException("Timestamp must be DateTimeKind.Utc.");
    }
}
