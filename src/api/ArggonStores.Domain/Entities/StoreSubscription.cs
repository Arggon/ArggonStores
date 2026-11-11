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
    public decimal? Gmv90Ars { get; private set; }
    public DateTime? VolumePeriodStart { get; private set; }
    public DateTime? VolumePeriodEnd { get; private set; }
    public DateOnly? VolumeWindowStart { get; private set; }
    public DateOnly? VolumeWindowEnd { get; private set; }
    public Guid? SuggestedPlanId { get; private set; }
    public Guid? PendingPlanId { get; private set; }
    public DateTime? BandNoticeSentAt { get; private set; }
    public DateTime? BandChangeEffectiveAt { get; private set; }
    /// <summary>
    /// Consecutive billing cycles observed at/below a lower band (#973 Slice 5 /
    /// <c>PARAM_BAND_DOWNGRADE_CYCLES</c>). Reset when volume returns to current/higher.
    /// Schema add-only — flag Data on the migration.
    /// </summary>
    public int BandDowngradeStreak { get; private set; }
    /// <summary>
    /// <see cref="CurrentPeriodStart"/> already counted toward <see cref="BandDowngradeStreak"/>.
    /// </summary>
    public DateTime? BandDowngradeCountedPeriodStart { get; private set; }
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
    /// Paid-cycle recovery (#973 PD2 / Slice 3b): PastDue / ReadOnly / Suspended → Active.
    /// Clears AccessMode, grace clocks, and suspended/readonly markers so gap reminders stop.
    /// <see cref="TransitionToActiveClearingAccessMode"/> remains the Awaiting-only path.
    /// </summary>
    public StoreSubscriptionEvent RecoverToActiveClearingGrace(DateTime nowUtc, DateTime? periodStart, DateTime? periodEnd)
    {
        EnsureUtc(nowUtc);
        if (Status is not (SubscriptionStatus.PastDue or SubscriptionStatus.ReadOnly or SubscriptionStatus.Suspended))
            throw new DomainValidationException(
                "Only PastDue, ReadOnly, or Suspended can recover to Active via the paid-cycle path.");

        var from = Status;
        Status = SubscriptionStatus.Active;
        AccessMode = null;
        GraceStartedAt = null;
        GraceKind = null;
        ReadOnlySince = null;
        SuspendedSince = null;
        ApplyPeriod(periodStart, periodEnd);
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.RecoveredToActive,
            nowUtc);
    }

    /// <summary>
    /// Verified first charge from AwaitingPaymentMethod → Active with period bounds (Slice 3b).
    /// </summary>
    /// <summary>Verified charge during Trial → Active (design §8).</summary>
    public StoreSubscriptionEvent ActivateFromTrialWithPeriod(DateTime nowUtc, DateTime? periodStart, DateTime? periodEnd)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.Trial)
            throw new DomainValidationException("Only Trial can activate via the trial paid-cycle path.");

        var from = Status;
        Status = SubscriptionStatus.Active;
        AccessMode = null;
        GraceKind = null;
        GraceStartedAt = null;
        ApplyPeriod(periodStart, periodEnd);
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.PaymentApplied,
            nowUtc);
    }

    /// <summary>Refresh period bounds while remaining Active (repeat charge).</summary>
    public void RefreshCurrentPeriod(DateTime nowUtc, DateTime periodStart, DateTime periodEnd)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.Active)
            throw new DomainValidationException("Only Active can refresh the current period in place.");
        ApplyPeriod(periodStart, periodEnd);
        Touch(nowUtc);
    }

    public StoreSubscriptionEvent ActivateFromAwaitingWithPeriod(DateTime nowUtc, DateTime? periodStart, DateTime? periodEnd)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.AwaitingPaymentMethod)
            throw new DomainValidationException("Only AwaitingPaymentMethod can transition to Active in this path.");

        var from = Status;
        Status = SubscriptionStatus.Active;
        ClearAccessModeOnLeaveAwaiting();
        GraceKind = null;
        GraceStartedAt = null;
        ApplyPeriod(periodStart, periodEnd);
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.PaymentApplied,
            nowUtc);
    }

    /// <summary>
    /// MP preapproval canceled / auto-cancel policy. Local Cancelled beats delayed success.
    /// Idempotent when already Cancelled.
    /// </summary>
    public StoreSubscriptionEvent? CancelFromMercadoPago(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status == SubscriptionStatus.Cancelled)
            return null;

        var from = Status;
        Status = SubscriptionStatus.Cancelled;
        AccessMode = null;
        CancelledAt ??= nowUtc;
        CancelReason = SubscriptionCancelReasons.MpAutoCancel;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            StoreSubscriptionEvent.Reasons.MpCancelled,
            nowUtc);
    }


    /// <summary>
    /// Daily band job: persist server GMV snapshot + SuggestedPlanId (UI only; never drives MP amount).
    /// </summary>
    public StoreSubscriptionEvent? RecordVolumeSnapshot(
        decimal volumeArs,
        decimal gmv90Ars,
        DateTime periodStartUtc,
        DateTime periodEndUtc,
        DateOnly windowStart,
        DateOnly windowEnd,
        Guid? suggestedPlanId,
        DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        EnsureUtc(periodStartUtc);
        EnsureUtc(periodEndUtc);
        if (volumeArs < 0)
            throw new DomainValidationException("VolumeSnapshotArs cannot be negative.");
        if (gmv90Ars < 0)
            throw new DomainValidationException("Gmv90Ars cannot be negative.");

        var changed = VolumeSnapshotArs != volumeArs
            || Gmv90Ars != gmv90Ars
            || VolumePeriodStart != periodStartUtc
            || VolumePeriodEnd != periodEndUtc
            || VolumeWindowStart != windowStart
            || VolumeWindowEnd != windowEnd
            || SuggestedPlanId != suggestedPlanId;
        VolumeSnapshotArs = volumeArs;
        Gmv90Ars = gmv90Ars;
        VolumePeriodStart = periodStartUtc;
        VolumePeriodEnd = periodEndUtc;
        VolumeWindowStart = windowStart;
        VolumeWindowEnd = windowEnd;
        SuggestedPlanId = suggestedPlanId;
        Touch(nowUtc);
        if (!changed)
            return null;
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            Status,
            Status,
            StoreSubscriptionEvent.Reasons.VolumeSnapshotChanged,
            nowUtc,
            payloadDigest: $"volume={volumeArs:F2};gmv90={gmv90Ars:F2};suggested={suggestedPlanId};win={windowStart:yyyy-MM-dd}..{windowEnd:yyyy-MM-dd}");
    }

    /// <summary>
    /// Lock a higher-band pending plan with notice clocks. Idempotent when the same PendingPlanId
    /// is already set (Security P3-1: do not clear for a later lower snapshot).
    /// </summary>
    public StoreSubscriptionEvent? NoticeHigherBand(Guid pendingPlanId, DateTime noticeSentAtUtc, DateTime effectiveAtUtc)
    {
        EnsureUtc(noticeSentAtUtc);
        EnsureUtc(effectiveAtUtc);
        if (pendingPlanId == Guid.Empty)
            throw new DomainValidationException("PendingPlanId is required.");
        if (pendingPlanId == PlanId)
            throw new DomainValidationException("PendingPlanId must differ from the current PlanId.");
        if (effectiveAtUtc < noticeSentAtUtc)
            throw new DomainValidationException("BandChangeEffectiveAt must be on/after BandNoticeSentAt.");

        if (PendingPlanId is { } existing)
        {
            // Locked: keep the first higher-band notice; Manager cancel is the only unlock.
            if (existing == pendingPlanId)
                return null;
            throw new DomainValidationException(
                "A pending band change is already locked; cancel it before noticing a different plan.");
        }

        PendingPlanId = pendingPlanId;
        BandNoticeSentAt = noticeSentAtUtc;
        BandChangeEffectiveAt = effectiveAtUtc;
        BandDowngradeStreak = 0;
        BandDowngradeCountedPeriodStart = null;
        Touch(noticeSentAtUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            Status,
            Status,
            StoreSubscriptionEvent.Reasons.BandNoticeSent,
            noticeSentAtUtc,
            payloadDigest: $"pending={pendingPlanId};effective={effectiveAtUtc:O}");
    }

    /// <summary>Manager unlock of a pending band notice (audit required).</summary>
    public StoreSubscriptionEvent CancelPendingBand(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (PendingPlanId is null)
            throw new DomainValidationException("No pending band change to cancel.");

        var digest = $"cancelledPending={PendingPlanId}";
        PendingPlanId = null;
        BandNoticeSentAt = null;
        BandChangeEffectiveAt = null;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            Status,
            Status,
            StoreSubscriptionEvent.Reasons.BandCancelled,
            nowUtc,
            payloadDigest: digest);
    }

    /// <summary>
    /// Apply locked pending plan after the notice window. Does not call Mercado Pago —
    /// the application layer PUTs <c>auto_recurring.transaction_amount</c> in a separate short step (Data D6).
    /// </summary>
    public StoreSubscriptionEvent ApplyPendingBandPlan(Guid expectedPendingPlanId, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (PendingPlanId != expectedPendingPlanId)
            throw new DomainValidationException("PendingPlanId does not match the plan being applied.");
        if (BandChangeEffectiveAt is null || nowUtc < BandChangeEffectiveAt.Value)
            throw new DomainValidationException("Band notice window has not elapsed.");

        var fromPlan = PlanId;
        PlanId = expectedPendingPlanId;
        PendingPlanId = null;
        BandNoticeSentAt = null;
        BandChangeEffectiveAt = null;
        BandDowngradeStreak = 0;
        BandDowngradeCountedPeriodStart = null;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            Status,
            Status,
            StoreSubscriptionEvent.Reasons.BandApplied,
            nowUtc,
            payloadDigest: $"fromPlan={fromPlan};toPlan={expectedPendingPlanId}");
    }

    /// <summary>
    /// Count one billing cycle toward a lower-band downgrade when volume still maps lower.
    /// Increments at most once per <see cref="CurrentPeriodStart"/>.
    /// </summary>
    public bool ObserveDowngradeCycle(Guid lowerPlanId, int requiredCycles, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (lowerPlanId == Guid.Empty || lowerPlanId == PlanId)
            return false;
        if (PendingPlanId is not null)
            return false; // upgrade lock wins
        if (CurrentPeriodStart is not { } periodStart)
            return false;
        if (BandDowngradeCountedPeriodStart == periodStart)
            return false;

        BandDowngradeCountedPeriodStart = periodStart;
        BandDowngradeStreak++;
        Touch(nowUtc);
        if (BandDowngradeStreak < requiredCycles)
            return false;

        // Schedule downgrade for the following charge: effective immediately for apply job
        // (amount PUT lands before next MP charge; no mid-cycle claw-back of past days).
        PendingPlanId = lowerPlanId;
        BandNoticeSentAt = nowUtc;
        BandChangeEffectiveAt = nowUtc;
        BandDowngradeStreak = 0;
        return true;
    }

    /// <summary>Reset downgrade hysteresis when volume is at/above the current band.</summary>
    public void ResetDowngradeStreak(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (BandDowngradeStreak == 0 && BandDowngradeCountedPeriodStart is null)
            return;
        BandDowngradeStreak = 0;
        BandDowngradeCountedPeriodStart = null;
        Touch(nowUtc);
    }

    /// <summary>
    /// Clear a cancelled/stale MpPreapprovalId so re-subscribe can create a new hosted preapproval
    /// on the same row (#973 PD5 / Slice 5). Allowed from Cancelled or Suspended only.
    /// </summary>
    public StoreSubscriptionEvent? ClearMpPreapprovalForResubscribe(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status is not (SubscriptionStatus.Cancelled or SubscriptionStatus.Suspended))
            throw new DomainValidationException(
                "MpPreapprovalId can only be cleared for re-subscribe from Cancelled or Suspended.");
        if (string.IsNullOrEmpty(MpPreapprovalId))
            return null;

        var digest = $"clearedPreapprovalLen={MpPreapprovalId.Length}";
        MpPreapprovalId = null;
        Touch(nowUtc);
        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            Status,
            Status,
            StoreSubscriptionEvent.Reasons.ResubscribeStarted,
            nowUtc,
            payloadDigest: digest);
    }

    /// <summary>
    /// Merchant botón de baja (#745 / Disp. 954/2025). Immediate
    /// <see cref="SubscriptionStatus.Cancelled"/> with <see cref="SubscriptionCancelReasons.Baja"/>
    /// (design-972 §4). Returns null when already Cancelled with Baja (idempotent).
    /// Throws when Cancelled with a different reason (handler maps to 409 not_eligible).
    /// </summary>
    public StoreSubscriptionEvent? CancelByBaja(DateTime nowUtc) =>
        CancelByMerchantCore(SubscriptionCancelReasons.Baja, StoreSubscriptionEvent.Reasons.MerchantBaja, nowUtc);

    /// <summary>
    /// Merchant botón de arrepentimiento (#745). Same shape as <see cref="CancelByBaja"/>.
    /// </summary>
    public StoreSubscriptionEvent? CancelByArrepentimiento(DateTime nowUtc) =>
        CancelByMerchantCore(
            SubscriptionCancelReasons.Arrepentimiento,
            StoreSubscriptionEvent.Reasons.MerchantArrepentimiento,
            nowUtc);

    private StoreSubscriptionEvent? CancelByMerchantCore(string cancelReason, string eventReason, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);

        if (Status == SubscriptionStatus.Cancelled)
        {
            if (string.Equals(CancelReason, cancelReason, StringComparison.Ordinal))
                return null;
            throw new DomainValidationException(
                "Subscription is already Cancelled with a different reason.");
        }

        var from = Status;
        Status = SubscriptionStatus.Cancelled;
        AccessMode = null;
        GraceStartedAt = null;
        GraceKind = null;
        ReadOnlySince = null;
        SuspendedSince = null;
        CancelledAt ??= nowUtc;
        CancelReason = cancelReason;
        Touch(nowUtc);

        return StoreSubscriptionEvent.Create(
            StoreId,
            Id,
            from,
            Status,
            eventReason,
            nowUtc);
    }

    private void ApplyPeriod(DateTime? periodStart, DateTime? periodEnd)
    {
        if (periodStart is { } ps)
        {
            EnsureUtc(ps);
            CurrentPeriodStart = ps;
        }
        if (periodEnd is { } pe)
        {
            EnsureUtc(pe);
            CurrentPeriodEnd = pe;
        }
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
