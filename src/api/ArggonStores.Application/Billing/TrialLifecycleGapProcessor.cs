using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Per-store gap policy (#973 Slice 4 + PD1 PastDue clocks). Domain transitions append
/// <see cref="StoreSubscriptionEvent"/>; this processor persists them and invalidates the
/// access cache. Never calls Mercado Pago ports. Never flips <c>Store.IsActive</c>.
/// </summary>
public sealed class TrialLifecycleGapProcessor : ITrialLifecycleGapProcessor
{
    private readonly BillingOptions _options;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly ILogger<TrialLifecycleGapProcessor> _logger;

    public TrialLifecycleGapProcessor(
        IOptions<BillingOptions> options,
        IStoreSubscriptionRepository subscriptions,
        IUnitOfWork unitOfWork,
        IStoreSubscriptionAccessCache accessCache,
        ILogger<TrialLifecycleGapProcessor> logger)
    {
        _options = options.Value;
        _subscriptions = subscriptions;
        _unitOfWork = unitOfWork;
        _accessCache = accessCache;
        _logger = logger;
    }

    public async Task ProcessStoreAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        if (!_options.SubscriptionsEnabled)
            return;

        if (nowUtc.Kind != DateTimeKind.Utc)
            nowUtc = DateTime.SpecifyKind(nowUtc.ToUniversalTime(), DateTimeKind.Utc);

        var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, cancellationToken);
        if (sub is null)
            return;

        var changed = false;

        // Reminder stubs only while still on Trial (before end-of-trial transition).
        if (sub.Status == SubscriptionStatus.Trial)
            changed |= await TryEmitTrialRemindersAsync(sub, nowUtc, cancellationToken);

        // Catch-up: apply every due clock in order within one tick.
        if (sub.Status == SubscriptionStatus.Trial && nowUtc >= sub.TrialEndsAt)
        {
            var evt = sub.EnterAwaitingPaymentMethodEndOfTrial(nowUtc);
            await _subscriptions.AddEventAsync(evt, cancellationToken);
            changed = true;
        }

        if (sub.Status == SubscriptionStatus.AwaitingPaymentMethod
            && sub.AccessMode == SubscriptionAccessMode.EndOfTrialGrace
            && sub.GraceStartedAt is { } trialGrace
            && nowUtc >= trialGrace.AddDays(_options.GraceDays))
        {
            var evt = sub.EnterReadOnly(nowUtc);
            await _subscriptions.AddEventAsync(evt, cancellationToken);
            changed = true;
        }

        if (sub.Status == SubscriptionStatus.PastDue
            && sub.GraceStartedAt is { } pastDueGrace
            && nowUtc >= pastDueGrace.AddDays(_options.PastDueReadOnlyFromDay))
        {
            var evt = sub.EnterReadOnly(nowUtc);
            await _subscriptions.AddEventAsync(evt, cancellationToken);
            changed = true;
        }

        if (sub.Status == SubscriptionStatus.ReadOnly && sub.GraceStartedAt is { } graceForSuspend)
        {
            var suspendDay = IsEndOfTrialPath(sub)
                ? _options.SuspendDays
                : _options.PastDueSuspendFromDay;
            if (nowUtc >= graceForSuspend.AddDays(suspendDay))
            {
                var evt = sub.EnterSuspended(nowUtc);
                await _subscriptions.AddEventAsync(evt, cancellationToken);
                changed = true;
            }
        }

        if (sub.Status == SubscriptionStatus.Suspended && sub.GraceStartedAt is { } graceForRetention)
        {
            var retentionDay = IsEndOfTrialPath(sub)
                ? _options.RetentionDaysAfterSuspend
                : _options.PastDueRetentionDays;
            if (nowUtc >= graceForRetention.AddDays(retentionDay))
            {
                var evt = sub.StartRetention(nowUtc);
                await _subscriptions.AddEventAsync(evt, cancellationToken);
                changed = true;
            }
        }

        if (!changed)
            return;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _accessCache.Invalidate(storeId);
        _logger.LogInformation(
            "Trial lifecycle gap applied for store {StoreId}; status now {Status}",
            storeId,
            sub.Status);
    }

    /// <summary>
    /// End-of-trial pins <see cref="StoreSubscription.GraceStartedAt"/> to
    /// <see cref="StoreSubscription.TrialEndsAt"/>. PastDue sets GraceStartedAt from the
    /// first decline (PD2), which will not equal TrialEndsAt.
    /// </summary>
    private static bool IsEndOfTrialPath(StoreSubscription sub) =>
        sub.GraceStartedAt is { } g && g == sub.TrialEndsAt;

    private async Task<bool> TryEmitTrialRemindersAsync(
        StoreSubscription sub,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var emitted = false;
        var days = _options.TrialReminderDaysBeforeEnd ?? [];
        foreach (var day in days.Distinct().OrderByDescending(d => d))
        {
            if (day <= 0)
                continue;

            // Inclusive window: fire once when now is within [TrialEndsAt - day, TrialEndsAt)
            // and at/after the day boundary (now >= TrialEndsAt - day).
            if (nowUtc >= sub.TrialEndsAt)
                continue;
            if (nowUtc < sub.TrialEndsAt.AddDays(-day))
                continue;

            var reason = day switch
            {
                14 => StoreSubscriptionEvent.Reasons.TrialReminder14d,
                7 => StoreSubscriptionEvent.Reasons.TrialReminder7d,
                1 => StoreSubscriptionEvent.Reasons.TrialReminder1d,
                _ => $"trial-reminder-{day}d",
            };

            if (await _subscriptions.HasEventWithReasonAsync(sub.Id, reason, cancellationToken))
                continue;

            var evt = StoreSubscriptionEvent.Create(
                sub.StoreId,
                sub.Id,
                fromStatus: sub.Status,
                toStatus: sub.Status,
                reason: reason,
                utcNow: nowUtc);
            await _subscriptions.AddEventAsync(evt, cancellationToken);
            emitted = true;
            _logger.LogInformation(
                "Trial reminder stub {Reason} for store {StoreId} (email deferred to #1005)",
                reason,
                sub.StoreId);
        }

        return emitted;
    }
}
