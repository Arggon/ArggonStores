using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Daily band job body (#973 Slice 5). Updates snapshot/Suggested/Pending under a short txn,
/// then PUTs MP amount outside any row lock (Data D6). Skips <see cref="SubscriptionStatus.Cancelled"/>.
/// </summary>
public sealed class BandEvaluationProcessor : IBandEvaluationProcessor
{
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
    private readonly ILogger<BandEvaluationProcessor> _logger;

    public BandEvaluationProcessor(
        IOptions<BillingOptions> options,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionPlanRepository plans,
        ISubscriptionPlanCatalog catalog,
        IStoreVolumeSnapshotSource volume,
        IPlatformMercadoPagoClient platformMp,
        IUnitOfWork unitOfWork,
        IStoreSubscriptionAccessCache accessCache,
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
        _logger = logger;
    }

    public async Task ProcessStoreAsync(
        Guid storeId,
        DateTime nowUtc,
        decimal? volumeOverrideArs = null,
        CancellationToken cancellationToken = default)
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
                if (volumeOverrideArs is { } forced)
                {
                    snap = new StoreVolumeSnapshot(
                        forced,
                        nowUtc.AddDays(-_options.GmvWindowDays),
                        nowUtc,
                        _options.GmvWindowDays);
                }
                else
                {
                    snap = await _volume.GetTrailingGmvAsync(
                        storeId, nowUtc, _options.GmvWindowDays, ct);
                }

                var matched = _catalog.MatchVolume(published, snap.Gmv30DayEquivalentArs);
                // B4 IsSelfServe=false: until quote accepted, charge B3 after notice if GMV crosses 40M.
                if (matched is { IsSelfServe: false })
                {
                    matched = published
                        .Where(p => p.IsPublished && p.IsSelfServe)
                        .OrderByDescending(p => p.VolumeMinArs)
                        .FirstOrDefault()
                        ?? matched;
                }

                var volumeEvt = sub.RecordVolumeSnapshot(
                    snap.Gmv30DayEquivalentArs,
                    snap.PeriodStartUtc,
                    snap.PeriodEndUtc,
                    matched?.Id,
                    nowUtc);
                if (volumeEvt is not null)
                    await _subscriptions.AddEventAsync(volumeEvt, ct);

                var currentPlan = await _plans.GetByIdAsync(sub.PlanId, ct);
                if (currentPlan is null || matched is null)
                {
                    await _unitOfWork.SaveChangesAsync(ct);
                    return null;
                }

                // Upgrade notice (Active with live preapproval only — charge-affecting).
                if (sub.Status == SubscriptionStatus.Active
                    && matched.VolumeMinArs > currentPlan.VolumeMinArs
                    && sub.PendingPlanId is null)
                {
                    var noticeDays = Math.Max(15, _options.BandUpgradeNoticeDays);
                    var noticeEvt = sub.NoticeHigherBand(
                        matched.Id,
                        nowUtc,
                        nowUtc.AddDays(noticeDays));
                    if (noticeEvt is not null)
                        await _subscriptions.AddEventAsync(noticeEvt, ct);
                }
                else if (sub.Status == SubscriptionStatus.Active
                         && matched.VolumeMinArs < currentPlan.VolumeMinArs
                         && sub.PendingPlanId is null)
                {
                    var scheduled = sub.ObserveDowngradeCycle(
                        matched.Id,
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
                                payloadDigest: $"downgradePending={matched.Id}"),
                            ct);
                    }
                }
                else if (sub.Status == SubscriptionStatus.Active
                         && matched.VolumeMinArs >= currentPlan.VolumeMinArs
                         && sub.PendingPlanId is null)
                {
                    sub.ResetDowngradeStreak(nowUtc);
                }

                // Apply due pending (upgrade or downgrade) — short txn only.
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
                    return new ApplyWork(pendingPlan.Id, pendingPlan.AmountArs, sub.MpPreapprovalId!, fromPlan);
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

        // Data D6: MP HTTP outside the DB lock / short txn.
        if (apply is { } work)
        {
            try
            {
                var updated = await _platformMp.UpdatePreapprovalAmountAsync(
                    work.MpPreapprovalId, work.AmountArs, cancellationToken);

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
                            StoreSubscriptionEvent.Reasons.MpAmountUpdated,
                            nowUtc,
                            providerReference: work.MpPreapprovalId,
                            payloadDigest:
                            $"fromPlan={work.FromPlanId};toPlan={work.ToPlanId};amount={work.AmountArs:F2};mpAmount={updated.AutoRecurringAmount:F2}"),
                        ct);
                    await _unitOfWork.SaveChangesAsync(ct);
                    return 1;
                }, cancellationToken);

                _accessCache.Invalidate(storeId);
                _logger.LogInformation(
                    "Band apply + MP amount update for store {StoreId}: plan {PlanId} amount {Amount}",
                    storeId,
                    work.ToPlanId,
                    work.AmountArs);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Plan flip already committed; alert and retry amount on next sweep (idempotent PUT).
                _logger.LogError(
                    ex,
                    "MP amount update failed after band apply for store {StoreId}; will retry",
                    storeId);
            }
        }
        else
        {
            _accessCache.Invalidate(storeId);
        }
    }

    private sealed record ApplyWork(
        Guid ToPlanId,
        decimal AmountArs,
        string MpPreapprovalId,
        Guid FromPlanId);
}
