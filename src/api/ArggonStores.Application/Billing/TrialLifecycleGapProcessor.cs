using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;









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


        if (sub.Status == SubscriptionStatus.Trial)
            changed |= await TryEmitTrialRemindersAsync(sub, nowUtc, cancellationToken);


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

        if (sub.Status == SubscriptionStatus.ReadOnly
            && sub.GraceStartedAt is { } graceForSuspend
            && sub.GraceKind is { } suspendKind)
        {
            var suspendDay = suspendKind == SubscriptionGraceKind.EndOfTrial
                ? _options.SuspendDays
                : _options.PastDueSuspendFromDay;
            if (nowUtc >= graceForSuspend.AddDays(suspendDay))
            {
                var evt = sub.EnterSuspended(nowUtc);
                await _subscriptions.AddEventAsync(evt, cancellationToken);
                changed = true;
            }
        }



        if (sub.Status == SubscriptionStatus.Suspended
            && sub.SuspendedSince is { } suspendedSince
            && sub.GraceKind is { } retentionKind)
        {
            var retentionDay = retentionKind == SubscriptionGraceKind.EndOfTrial
                ? _options.RetentionDaysAfterSuspend
                : _options.PastDueRetentionDays;
            if (nowUtc >= suspendedSince.AddDays(retentionDay))
            {
                var evt = sub.StartRetention(nowUtc);
                await _subscriptions.AddEventAsync(evt, cancellationToken);
                changed = true;
            }
        }

        if (!changed)
            return;

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {

            _logger.LogWarning(
                ex,
                "Trial lifecycle gap concurrency conflict for store {StoreId}; next sweep will retry",
                storeId);
            return;
        }

        _accessCache.Invalidate(storeId);
        _logger.LogInformation(
            "Trial lifecycle gap applied for store {StoreId}; status now {Status}",
            storeId,
            sub.Status);
    }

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
