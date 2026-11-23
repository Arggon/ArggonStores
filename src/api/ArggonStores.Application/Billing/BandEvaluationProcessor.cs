using System.Diagnostics.Metrics;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;







public sealed class BandEvaluationProcessor : IBandEvaluationProcessor
{
    private static readonly Meter Meter = new("ArggonStores.Billing.BandEvaluation");
    private static readonly Counter<long> AmountBindMismatch =
        Meter.CreateCounter<long>("billing.band.amount_bind_mismatch");
    private static readonly Counter<long> AmountReconcileExhausted =
        Meter.CreateCounter<long>("billing.band.amount_reconcile_exhausted");
    private static readonly Counter<long> EnterpriseThresholdCrossed =
        Meter.CreateCounter<long>("billing.band.enterprise_threshold_crossed");
    private static readonly Counter<long> B4Clamped =
        Meter.CreateCounter<long>("billing.band.b4_clamped");

    private static readonly SubscriptionStatus[] InScopeStatuses =
    [
        SubscriptionStatus.Trial,
        SubscriptionStatus.Active,
        SubscriptionStatus.AwaitingPaymentMethod,
        SubscriptionStatus.PastDue,
        SubscriptionStatus.ReadOnly,
        SubscriptionStatus.Suspended,
    ];

    private readonly BillingOptions _options;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionPlanRepository _plans;
    private readonly ISubscriptionPlanCatalog _catalog;
    private readonly IStoreVolumeSnapshotSource _volume;
    private readonly IPlatformMercadoPagoClient _platformMp;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly TimeProvider _time;
    private readonly ILogger<BandEvaluationProcessor> _logger;


    private decimal? _testVolumeOverrideArs;

    public BandEvaluationProcessor(
        IOptions<BillingOptions> options,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionPlanRepository plans,
        ISubscriptionPlanCatalog catalog,
        IStoreVolumeSnapshotSource volume,
        IPlatformMercadoPagoClient platformMp,
        IUnitOfWork unitOfWork,
        IStoreSubscriptionAccessCache accessCache,
        TimeProvider time,
        ILogger<BandEvaluationProcessor> logger)
    {
        _options = options.Value;
        _subscriptions = subscriptions;
        _plans = plans;
        _catalog = catalog;
        _volume = volume;
        _platformMp = platformMp;
        _unitOfWork = unitOfWork;
        _accessCache = accessCache;
        _time = time;
        _logger = logger;
    }


    internal void SetTestVolumeOverrideArs(decimal? volumeOverrideArs) =>
        _testVolumeOverrideArs = volumeOverrideArs;

    public Task ProcessStoreAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ProcessStoreCoreAsync(storeId, nowUtc, cancellationToken);

    private async Task ProcessStoreCoreAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (!_options.SubscriptionsEnabled)
            return;

        if (nowUtc.Kind != DateTimeKind.Utc)
            nowUtc = DateTime.SpecifyKind(nowUtc.ToUniversalTime(), DateTimeKind.Utc);

        ApplyWork? apply = null;

        try
        {
            apply = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, ct);
                if (sub is null)
                    return null;
                if (sub.Status == SubscriptionStatus.Cancelled)
                    return null;
                if (!InScopeStatuses.Contains(sub.Status))
                    return null;

                var published = await _catalog.GetPublishedAsync(ct);
                StoreVolumeSnapshot snap;
                if (_testVolumeOverrideArs is { } forced)
                {
                    var window = BandGmvMath.ResolveArtWindow(nowUtc, _options.GmvWindowDays);

                    snap = new StoreVolumeSnapshot(
                        Gmv90Ars: forced,
                        Gmv30DayEquivalentArs: forced,
                        PeriodStartUtc: window.StartUtc,
                        PeriodEndUtc: window.EndUtc,
                        WindowStart: window.WindowStart,
                        WindowEnd: window.WindowEnd,
                        DaysCovered: _options.GmvWindowDays);
                }
                else
                {
                    snap = await _volume.GetTrailingGmvAsync(
                        storeId, nowUtc, _options.GmvWindowDays, ct);
                }

                var rawMatched = _catalog.MatchVolume(published, snap.Gmv30DayEquivalentArs);
                var chargeMatched = rawMatched;
                if (rawMatched is { IsSelfServe: false })
                {

                    chargeMatched = published
                        .Where(p => p.IsPublished && p.IsSelfServe)
                        .OrderByDescending(p => p.VolumeMinArs)
                        .FirstOrDefault()
                        ?? rawMatched;
                }


                var priorSuggestedPlanId = sub.SuggestedPlanId;

                var volumeEvt = sub.RecordVolumeSnapshot(
                    snap.Gmv30DayEquivalentArs,
                    snap.Gmv90Ars,
                    snap.PeriodStartUtc,
                    snap.PeriodEndUtc,
                    snap.WindowStart,
                    snap.WindowEnd,
                    rawMatched?.Id,
                    nowUtc);
                if (volumeEvt is not null)
                    await _subscriptions.AddEventAsync(volumeEvt, ct);





                if (rawMatched is { IsSelfServe: false } matchedEnterprise
                    && priorSuggestedPlanId != matchedEnterprise.Id)
                {
                    B4Clamped.Add(1);



                    var chargePlanId = (chargeMatched ?? matchedEnterprise).Id;
                    await _subscriptions.AddEventAsync(
                        StoreSubscriptionEvent.Create(
                            sub.StoreId,
                            sub.Id,
                            sub.Status,
                            sub.Status,
                            StoreSubscriptionEvent.Reasons.BandB4Clamped,
                            nowUtc,
                            payloadDigest:
                            $"matched={matchedEnterprise.Id};charge={chargePlanId};gmv30={snap.Gmv30DayEquivalentArs:F2}"),
                        ct);




                    var enterpriseFloor = matchedEnterprise.VolumeMinArs;
                    EnterpriseThresholdCrossed.Add(1);
                    await _subscriptions.AddEventAsync(
                        StoreSubscriptionEvent.Create(
                            sub.StoreId,
                            sub.Id,
                            sub.Status,
                            sub.Status,
                            StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold,
                            nowUtc,
                            payloadDigest:
                            $"gmv30={snap.Gmv30DayEquivalentArs:F2};threshold={enterpriseFloor:F0}"),
                        ct);
                    _logger.LogInformation(
                        "Band enterprise threshold crossed (internal) store={StoreId} gmv30={Gmv}",
                        storeId,
                        snap.Gmv30DayEquivalentArs);
                }

                var currentPlan = await _plans.GetByIdAsync(sub.PlanId, ct);
                if (currentPlan is null || chargeMatched is null)
                {
                    await _unitOfWork.SaveChangesAsync(ct);
                    return null;
                }


                var historyOk = snap.DaysCovered >= _options.GmvWindowDays;

                if (sub.Status == SubscriptionStatus.Active
                    && historyOk
                    && chargeMatched.VolumeMinArs > currentPlan.VolumeMinArs
                    && sub.PendingPlanId is null)
                {
                    var noticeDays = Math.Max(15, _options.BandUpgradeNoticeDays);
                    var effectiveAt = ResolveUpgradeEffectiveAt(sub, nowUtc, noticeDays);
                    var noticeEvt = sub.NoticeHigherBand(
                        chargeMatched.Id,
                        nowUtc,
                        effectiveAt);
                    if (noticeEvt is not null)
                        await _subscriptions.AddEventAsync(noticeEvt, ct);
                }
                else if (sub.Status == SubscriptionStatus.Active
                         && historyOk
                         && chargeMatched.VolumeMinArs < currentPlan.VolumeMinArs
                         && sub.PendingPlanId is null)
                {
                    var scheduled = sub.ObserveDowngradeCycle(
                        chargeMatched.Id,
                        Math.Max(1, _options.BandDowngradeCycles),
                        nowUtc);
                    if (scheduled)
                    {
                        await _subscriptions.AddEventAsync(
                            StoreSubscriptionEvent.Create(
                                sub.StoreId,
                                sub.Id,
                                sub.Status,
                                sub.Status,
                                StoreSubscriptionEvent.Reasons.BandNoticeSent,
                                nowUtc,
                                payloadDigest: $"downgradePending={chargeMatched.Id}"),
                            ct);
                    }
                }
                else if (sub.Status == SubscriptionStatus.Active
                         && chargeMatched.VolumeMinArs >= currentPlan.VolumeMinArs
                         && sub.PendingPlanId is null)
                {
                    sub.ResetDowngradeStreak(nowUtc);
                }
                else if (!historyOk && sub.BandDowngradeStreak > 0)
                {

                    sub.ResetDowngradeStreak(nowUtc);
                }

                if (sub.PendingPlanId is { } pending
                    && sub.BandChangeEffectiveAt is { } effective
                    && nowUtc >= effective
                    && sub.Status == SubscriptionStatus.Active
                    && !string.IsNullOrEmpty(sub.MpPreapprovalId))
                {
                    var pendingPlan = await _plans.GetByIdAsync(pending, ct);
                    if (pendingPlan is null)
                    {
                        await _unitOfWork.SaveChangesAsync(ct);
                        return null;
                    }

                    var fromPlan = sub.PlanId;
                    var applied = sub.ApplyPendingBandPlan(pending, nowUtc);
                    await _subscriptions.AddEventAsync(applied, ct);
                    await _unitOfWork.SaveChangesAsync(ct);
                    return new ApplyWork(
                        pendingPlan.Id,
                        pendingPlan.AmountArs,
                        sub.MpPreapprovalId!,
                        fromPlan,
                        sub.ExternalReference);
                }

                await _unitOfWork.SaveChangesAsync(ct);
                return null;
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(
                ex,
                "Band evaluation concurrency conflict for store {StoreId}; next sweep will retry",
                storeId);
            return;
        }

        if (apply is { } work)
        {
            try
            {
                await PutAndAuditAsync(
                    storeId,
                    work.MpPreapprovalId,
                    work.ExternalReference,
                    work.AmountArs,
                    work.FromPlanId,
                    work.ToPlanId,
                    nowUtc,
                    isReconcile: false,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex,
                    "MP amount update failed after band apply for store {StoreId}; will reconcile next sweep",
                    storeId);
            }
        }
        else
        {
            await ReconcileCommittedAmountAsync(storeId, nowUtc, cancellationToken);
        }

        _accessCache.Invalidate(storeId);
    }





    internal static DateTime ResolveUpgradeEffectiveAt(
        StoreSubscription sub,
        DateTime noticeSentAtUtc,
        int noticeDays)
    {
        var floor = noticeSentAtUtc.AddDays(Math.Max(15, noticeDays));
        if (sub.CurrentPeriodEnd is not { } periodEnd)
            return floor;


        var candidate = periodEnd;

        for (var i = 0; i < 24 && candidate < floor; i++)
            candidate = candidate.AddMonths(1);
        return candidate < floor ? floor : candidate;
    }

    private async Task ReconcileCommittedAmountAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        string? preapprovalId = null;
        string? externalReference = null;
        Guid planId = default;
        decimal planAmount = 0m;

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, ct);
            if (sub is null
                || sub.Status != SubscriptionStatus.Active
                || string.IsNullOrEmpty(sub.MpPreapprovalId))
                return 0;

            var plan = await _plans.GetByIdAsync(sub.PlanId, ct);
            if (plan is null)
                return 0;

            preapprovalId = sub.MpPreapprovalId;
            externalReference = sub.ExternalReference;
            planId = plan.Id;
            planAmount = plan.AmountArs;
            return 1;
        }, cancellationToken);

        if (preapprovalId is null || string.IsNullOrWhiteSpace(externalReference))
            return;

        PlatformPreapprovalSnapshot? snap;
        try
        {
            var get = await _platformMp.GetPreapprovalAsync(preapprovalId, cancellationToken);
            snap = get.SnapshotOrNull();
            if (get is PlatformPreapprovalGetResult.Invalid)
            {
                _logger.LogWarning(
                    "MP GET preapproval malformed during amount reconcile for store {StoreId} preapprovalLen={Len}",
                    storeId,
                    preapprovalId.Length);
                return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("MP GET preapproval failed during amount reconcile for store {StoreId}", storeId);
            return;
        }

        if (snap is null)
            return;

        if (!TryValidatePreapprovalBind(storeId, preapprovalId, externalReference, snap, out _))
            return;

        if (BandGmvMath.AmountsMatch(snap.AutoRecurringAmount, planAmount))
            return;

        var maxAttempts = Math.Clamp(
            _options.BandAmountReconcileMaxAttempts <= 0 ? 2 : _options.BandAmountReconcileMaxAttempts,
            1,
            5);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await PutAndAuditAsync(
                    storeId,
                    preapprovalId,
                    externalReference,
                    planAmount,
                    fromPlanId: planId,
                    toPlanId: planId,
                    nowUtc,
                    isReconcile: true,
                    cancellationToken);
                return;
            }
            catch (PlatformMercadoPagoRequestException)
            {

                _logger.LogWarning(
                    "MP amount reconcile permanent fault for store {StoreId}; aborting retries",
                    storeId);
                await PersistReconcileExhaustedAsync(
                    storeId, preapprovalId, planId, planAmount, nowUtc, cause: "permanent_4xx", cancellationToken);
                return;
            }
            catch (PlatformMercadoPagoUpstreamException ex)
            {
                _logger.LogWarning(
                    "MP amount reconcile attempt {Attempt}/{Max} upstream for store {StoreId}",
                    attempt,
                    maxAttempts,
                    storeId);
                if (attempt == maxAttempts)
                {
                    await PersistReconcileExhaustedAsync(
                        storeId, preapprovalId, planId, planAmount, nowUtc, cause: "upstream_exhausted", cancellationToken);
                    return;
                }


                var delayMs = ex.RateLimited
                    ? 500 * attempt * attempt
                    : 200 * attempt;
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), _time, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException
                && !cancellationToken.IsCancellationRequested)
            {




                _logger.LogWarning(
                    "MP amount reconcile unclassified fault for store {StoreId}; aborting without retry",
                    storeId);
                await PersistReconcileExhaustedAsync(
                    storeId, preapprovalId, planId, planAmount, nowUtc, cause: "unclassified", cancellationToken);
                return;
            }
        }
    }

    private async Task PersistReconcileExhaustedAsync(
        Guid storeId,
        string preapprovalId,
        Guid planId,
        decimal planAmount,
        DateTime nowUtc,
        string cause,
        CancellationToken cancellationToken)
    {
        AmountReconcileExhausted.Add(1);
        _logger.LogError(
            "MP amount reconcile exhausted for store {StoreId}; drift signal persisted cause={Cause}",
            storeId,
            cause);
        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, ct);
                if (sub is null)
                    return 0;
                await _subscriptions.AddEventAsync(
                    StoreSubscriptionEvent.Create(
                        sub.StoreId,
                        sub.Id,
                        sub.Status,
                        sub.Status,
                        StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted,
                        nowUtc,
                        providerReference: preapprovalId,
                        payloadDigest: $"plan={planId};amount={planAmount:F2};cause={cause}"),
                    ct);
                await _unitOfWork.SaveChangesAsync(ct);
                return 1;
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to persist reconcile-exhausted audit for store {StoreId}", storeId);
        }
    }

    private async Task PutAndAuditAsync(
        Guid storeId,
        string preapprovalId,
        string expectedExternalReference,
        decimal amountArs,
        Guid fromPlanId,
        Guid toPlanId,
        DateTime nowUtc,
        bool isReconcile,
        CancellationToken cancellationToken)
    {

        PlatformPreapprovalSnapshot? remote;
        try
        {
            var get = await _platformMp.GetPreapprovalAsync(preapprovalId, cancellationToken);
            remote = get.SnapshotOrNull();
            if (get is PlatformPreapprovalGetResult.Invalid)
            {
                _logger.LogWarning(
                    "MP GET before amount PUT malformed store={StoreId} preapprovalLen={Len}",
                    storeId,
                    preapprovalId.Length);
                return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                "MP GET before amount PUT failed store={StoreId} preapprovalLen={Len}",
                storeId,
                preapprovalId.Length);
            throw;
        }

        if (!TryValidatePreapprovalBind(storeId, preapprovalId, expectedExternalReference, remote, out _))
            return;


        Guid livePlanId = toPlanId;
        decimal liveAmount = amountArs;
        string livePreapproval = preapprovalId;
        string liveExternalRef = expectedExternalReference;
        var stillValid = false;
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, ct);
            if (sub is null || sub.Status != SubscriptionStatus.Active)
                return 0;
            if (!string.Equals(sub.MpPreapprovalId, preapprovalId, StringComparison.Ordinal))
                return 0;
            var plan = await _plans.GetByIdAsync(sub.PlanId, ct);
            if (plan is null)
                return 0;
            if (!BandGmvMath.AmountsMatch(plan.AmountArs, amountArs) && isReconcile)
            {

                return 0;
            }

            if (!isReconcile && sub.PlanId != toPlanId)
                return 0;

            livePlanId = plan.Id;
            liveAmount = plan.AmountArs;
            livePreapproval = sub.MpPreapprovalId!;
            liveExternalRef = sub.ExternalReference;
            stillValid = true;
            return 1;
        }, cancellationToken);

        if (!stillValid)
        {
            _logger.LogInformation(
                "Amount PUT aborted after CAS re-read for store {StoreId} (plan/preapproval changed)",
                storeId);
            return;
        }

        var idempotencyKey = BandGmvMath.AmountPutIdempotencyKey(
            storeId, livePreapproval, liveAmount, livePlanId);

        var updated = await _platformMp.UpdatePreapprovalAmountAsync(
            livePreapproval, liveAmount, idempotencyKey, cancellationToken);

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, ct);
            if (sub is null)
                return 0;

            if (!string.Equals(sub.MpPreapprovalId, livePreapproval, StringComparison.Ordinal))
                return 0;
            var plan = await _plans.GetByIdAsync(sub.PlanId, ct);
            if (plan is null || !BandGmvMath.AmountsMatch(plan.AmountArs, liveAmount))
                return 0;

            var reason = isReconcile
                ? StoreSubscriptionEvent.Reasons.MpAmountReconciled
                : StoreSubscriptionEvent.Reasons.MpAmountUpdated;
            await _subscriptions.AddEventAsync(
                StoreSubscriptionEvent.Create(
                    sub.StoreId,
                    sub.Id,
                    sub.Status,
                    sub.Status,
                    reason,
                    nowUtc,
                    providerReference: livePreapproval,
                    payloadDigest:
                    $"fromPlan={fromPlanId};toPlan={livePlanId};amount={liveAmount:F2};mpAmount={updated.AutoRecurringAmount:F2};reconcile={isReconcile}"),
                ct);
            await _unitOfWork.SaveChangesAsync(ct);
            return 1;
        }, cancellationToken);

        _logger.LogInformation(
            "MP amount {Kind} for store {StoreId}: plan {PlanId} amount {Amount}",
            isReconcile ? "reconcile" : "update",
            storeId,
            livePlanId,
            liveAmount);
    }

    private bool TryValidatePreapprovalBind(
        Guid storeId,
        string expectedPreapprovalId,
        string expectedExternalReference,
        PlatformPreapprovalSnapshot? remote,
        out string detail)
    {
        detail = "";
        var remoteId = remote?.Id?.Trim() ?? string.Empty;
        var remoteRef = remote?.ExternalReference?.Trim() ?? string.Empty;
        var idOk = string.Equals(remoteId, expectedPreapprovalId.Trim(), StringComparison.Ordinal);
        var refOk = !string.IsNullOrEmpty(expectedExternalReference)
            && string.Equals(remoteRef, expectedExternalReference, StringComparison.Ordinal);
        if (remote is not null && idOk && refOk)
            return true;

        AmountBindMismatch.Add(1);
        _logger.LogWarning(
            "Band amount MP preapproval bind mismatch store={StoreId} preapprovalLen={Len} hasRemote={HasRemote} idMatch={IdMatch} refMatch={RefMatch} expectedRefLen={ExpectedRefLen} remoteRefLen={RemoteRefLen}",
            storeId,
            expectedPreapprovalId.Length,
            remote is not null,
            idOk,
            refOk,
            expectedExternalReference.Length,
            remoteRef.Length);
        detail = "bind_mismatch";
        return false;
    }

    private sealed record ApplyWork(
        Guid ToPlanId,
        decimal AmountArs,
        string MpPreapprovalId,
        Guid FromPlanId,
        string ExternalReference);
}
