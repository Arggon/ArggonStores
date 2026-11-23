using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;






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





    public int BandDowngradeStreak { get; private set; }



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





    public void TransitionToActiveClearingAccessMode(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != SubscriptionStatus.AwaitingPaymentMethod)
            throw new DomainValidationException("Only AwaitingPaymentMethod can transition to Active in this path.");


        Status = SubscriptionStatus.Active;
        ClearAccessModeOnLeaveAwaiting();
        GraceKind = null;
        Touch(nowUtc);
    }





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





    public bool ObserveDowngradeCycle(Guid lowerPlanId, int requiredCycles, DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (lowerPlanId == Guid.Empty || lowerPlanId == PlanId)
            return false;
        if (PendingPlanId is not null)
            return false;
        if (CurrentPeriodStart is not { } periodStart)
            return false;
        if (BandDowngradeCountedPeriodStart == periodStart)
            return false;

        BandDowngradeCountedPeriodStart = periodStart;
        BandDowngradeStreak++;
        Touch(nowUtc);
        if (BandDowngradeStreak < requiredCycles)
            return false;



        PendingPlanId = lowerPlanId;
        BandNoticeSentAt = nowUtc;
        BandChangeEffectiveAt = nowUtc;
        BandDowngradeStreak = 0;
        return true;
    }


    public void ResetDowngradeStreak(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (BandDowngradeStreak == 0 && BandDowngradeCountedPeriodStart is null)
            return;
        BandDowngradeStreak = 0;
        BandDowngradeCountedPeriodStart = null;
        Touch(nowUtc);
    }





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







    public StoreSubscriptionEvent? CancelByBaja(DateTime nowUtc) =>
        CancelByMerchantCore(SubscriptionCancelReasons.Baja, StoreSubscriptionEvent.Reasons.MerchantBaja, nowUtc);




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
