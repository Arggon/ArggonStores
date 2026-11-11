using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing;

public interface IApplySubscriptionPayment
{
    /// <summary>
    /// Apply a verified authorized-payment snapshot. Caller inserted the inbox row first
    /// and holds <c>RunAs(storeId)</c> with an open unit-of-work transaction.
    /// </summary>
    Task ApplyAuthorizedPaymentAsync(
        StoreSubscription subscription,
        PlatformPaymentSnapshot payment,
        decimal? expectedPlanAmountArs,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task ApplyPreapprovalAsync(
        StoreSubscription subscription,
        PlatformPreapprovalSnapshot preapproval,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
}

/// <summary>Persists charges / invoice hooks for Slice 3b (implemented in Infrastructure).</summary>
public interface ISubscriptionBillingLedger
{
    Task<bool> ChargeExistsAsync(string providerPaymentId, CancellationToken cancellationToken = default);
    Task AddChargeAsync(SubscriptionCharge charge, CancellationToken cancellationToken = default);
    Task AddHookAsync(SubscriptionInvoiceHook hook, CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);

    /// <summary>#745 arrepentimiento: tracked Approved charges for the subscription (under RunAs).</summary>
    Task<IReadOnlyList<SubscriptionCharge>> ListApprovedChargesForSubscriptionAsync(
        Guid storeSubscriptionId,
        CancellationToken cancellationToken = default);
}

/// <summary>#973 Slice 3b / PD2 paid-cycle apply — charge + status + hook + event, then Invalidate after commit.</summary>
public sealed class ApplySubscriptionPayment : IApplySubscriptionPayment
{
    private readonly ISubscriptionBillingLedger _ledger;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ILogger<ApplySubscriptionPayment> _logger;

    public ApplySubscriptionPayment(
        ISubscriptionBillingLedger ledger,
        IStoreSubscriptionRepository subscriptions,
        ILogger<ApplySubscriptionPayment> logger)
    {
        _ledger = ledger;
        _subscriptions = subscriptions;
        _logger = logger;
    }

    public async Task ApplyAuthorizedPaymentAsync(
        StoreSubscription subscription,
        PlatformPaymentSnapshot payment,
        decimal? expectedPlanAmountArs,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(payment);

        if (!string.Equals(payment.CurrencyId, "ARS", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "Subscription payment {PaymentId} ignored: currency is not ARS",
                payment.Id);
            return;
        }

        if (!string.Equals(payment.PreapprovalId, subscription.MpPreapprovalId, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Subscription payment {PaymentId} ignored: preapproval id mismatch for store {StoreId}",
                payment.Id,
                subscription.StoreId);
            return;
        }

        if (subscription.Status == SubscriptionStatus.Cancelled)
        {
            await RecordLatePaymentOnCancelledAsync(subscription, payment, nowUtc, cancellationToken);
            return;
        }

        if (PlatformSubscriptionWebhookMatrix.IsPastDueSignal(payment.InvoiceStatus, payment.Status))
        {
            await EnterPastDueOnceAsync(subscription, nowUtc, cancellationToken);
            return;
        }

        if (!PlatformSubscriptionWebhookMatrix.IsApprovedPayment(payment.Status))
        {
            _logger.LogInformation(
                "Subscription payment {PaymentId} no-op: invoice={InvoiceStatus} payment={PaymentStatus}",
                payment.Id,
                payment.InvoiceStatus,
                payment.Status);
            return;
        }

        if (await _ledger.ChargeExistsAsync(payment.Id, cancellationToken))
            return;

        var amountMismatch = expectedPlanAmountArs is { } expected
            && payment.TransactionAmount != expected;

        var charge = SubscriptionCharge.CreateApproved(
            subscription.StoreId,
            subscription.Id,
            subscription.PlanId,
            payment.TransactionAmount,
            payment.Id,
            nowUtc,
            refundPending: false,
            gmv90Ars: subscription.Gmv90Ars,
            windowStart: subscription.VolumeWindowStart,
            windowEnd: subscription.VolumeWindowEnd);
        await _ledger.AddChargeAsync(charge, cancellationToken);

        var periodStart = nowUtc;
        var periodEnd = nowUtc.AddMonths(1);
        StoreSubscriptionEvent statusEvent;
        switch (subscription.Status)
        {
            case SubscriptionStatus.AwaitingPaymentMethod:
                statusEvent = subscription.ActivateFromAwaitingWithPeriod(nowUtc, periodStart, periodEnd);
                break;
            case SubscriptionStatus.PastDue:
            case SubscriptionStatus.ReadOnly:
            case SubscriptionStatus.Suspended:
                statusEvent = subscription.RecoverToActiveClearingGrace(nowUtc, periodStart, periodEnd);
                break;
            case SubscriptionStatus.Active:
                subscription.RefreshCurrentPeriod(nowUtc, periodStart, periodEnd);
                statusEvent = StoreSubscriptionEvent.Create(
                    subscription.StoreId,
                    subscription.Id,
                    SubscriptionStatus.Active,
                    SubscriptionStatus.Active,
                    StoreSubscriptionEvent.Reasons.PaymentApplied,
                    nowUtc,
                    providerReference: payment.Id);
                break;
            case SubscriptionStatus.Trial:
                statusEvent = subscription.ActivateFromTrialWithPeriod(nowUtc, periodStart, periodEnd);
                break;
            default:
                _logger.LogWarning(
                    "Subscription payment {PaymentId} approved but status {Status} has no transition",
                    payment.Id,
                    subscription.Status);
                return;
        }

        await _subscriptions.AddEventAsync(statusEvent, cancellationToken);

        if (amountMismatch)
        {
            await _subscriptions.AddEventAsync(
                StoreSubscriptionEvent.Create(
                    subscription.StoreId,
                    subscription.Id,
                    subscription.Status,
                    subscription.Status,
                    StoreSubscriptionEvent.Reasons.PaymentAmountMismatch,
                    nowUtc,
                    providerReference: payment.Id,
                    payloadDigest: $"expected={expectedPlanAmountArs};actual={payment.TransactionAmount}"),
                cancellationToken);
            _logger.LogWarning(
                "Subscription payment amount mismatch for store {StoreId}: expected {Expected} actual {Actual}",
                subscription.StoreId,
                expectedPlanAmountArs,
                payment.TransactionAmount);
        }

        await _ledger.AddHookAsync(
            SubscriptionInvoiceHook.CreatePending(
                subscription.StoreId,
                subscription.Id,
                payment.Id,
                payment.TransactionAmount,
                nowUtc),
            cancellationToken);

        await _ledger.SaveAsync(cancellationToken);
    }

    public async Task ApplyPreapprovalAsync(
        StoreSubscription subscription,
        PlatformPreapprovalSnapshot preapproval,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(preapproval);

        if (!string.Equals(preapproval.Id, subscription.MpPreapprovalId, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Preapproval {PreapprovalId} ignored: id mismatch for store {StoreId}",
                preapproval.Id,
                subscription.StoreId);
            return;
        }

        if (!PlatformSubscriptionWebhookMatrix.IsPreapprovalCanceled(preapproval.Status))
        {
            _logger.LogDebug(
                "Preapproval {PreapprovalId} status {Status} — no Status change",
                preapproval.Id,
                preapproval.Status);
            return;
        }

        var evt = subscription.CancelFromMercadoPago(nowUtc);
        if (evt is not null)
            await _subscriptions.AddEventAsync(evt, cancellationToken);
        await _ledger.SaveAsync(cancellationToken);
    }

    private async Task EnterPastDueOnceAsync(
        StoreSubscription subscription,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (subscription.Status == SubscriptionStatus.PastDue)
            return; // do not set a second GraceStartedAt

        if (subscription.Status != SubscriptionStatus.Active)
        {
            _logger.LogInformation(
                "PastDue signal ignored for store {StoreId}: status is {Status}",
                subscription.StoreId,
                subscription.Status);
            return;
        }

        var evt = subscription.EnterPastDue(graceStartedAt: nowUtc, nowUtc: nowUtc);
        await _subscriptions.AddEventAsync(evt, cancellationToken);
        await _ledger.SaveAsync(cancellationToken);
    }

    private async Task RecordLatePaymentOnCancelledAsync(
        StoreSubscription subscription,
        PlatformPaymentSnapshot payment,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (!PlatformSubscriptionWebhookMatrix.IsApprovedPayment(payment.Status))
            return;
        if (await _ledger.ChargeExistsAsync(payment.Id, cancellationToken))
            return;

        await _ledger.AddChargeAsync(
            SubscriptionCharge.CreateApproved(
                subscription.StoreId,
                subscription.Id,
                subscription.PlanId,
                payment.TransactionAmount,
                payment.Id,
                nowUtc,
                refundPending: true,
                gmv90Ars: subscription.Gmv90Ars,
                windowStart: subscription.VolumeWindowStart,
                windowEnd: subscription.VolumeWindowEnd),
            cancellationToken);
        await _subscriptions.AddEventAsync(
            StoreSubscriptionEvent.Create(
                subscription.StoreId,
                subscription.Id,
                SubscriptionStatus.Cancelled,
                SubscriptionStatus.Cancelled,
                StoreSubscriptionEvent.Reasons.LatePaymentOnCancelled,
                nowUtc,
                providerReference: payment.Id),
            cancellationToken);
        _logger.LogWarning(
            "ALERT late-payment-on-cancelled store {StoreId} payment {PaymentId} amount {Amount} — manual refund required",
            subscription.StoreId,
            payment.Id,
            payment.TransactionAmount);
        await _ledger.SaveAsync(cancellationToken);
    }
}
