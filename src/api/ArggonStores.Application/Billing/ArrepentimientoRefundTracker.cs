using System.Diagnostics.Metrics;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Shared.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

/// <summary>
/// #1210: settle <c>RefundPending</c> arrepentimiento charges via platform MP refunds,
/// then append a decided constancia version (never mutate ContentBody) and mark Mi suscripción delivered.
/// Decided version waits until <b>all</b> RefundPending charges for the subscription have settled (Legal #1218).
/// </summary>
public interface IArrepentimientoRefundTracker
{
    Task<int> SweepAsync(CancellationToken cancellationToken = default);
}

public sealed class ArrepentimientoRefundTracker : IArrepentimientoRefundTracker
{
    public const string PlatformSweepReason = "arrepentimiento-auto-refund";
    public const int DefaultBatchSize = 50;
    public const string MeterName = ArrepentimientoRefundMeters.Name;

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> SucceededCounter = Meter.CreateCounter<long>("billing.arrep_refund.succeeded");
    private static readonly Counter<long> FailedCounter = Meter.CreateCounter<long>("billing.arrep_refund.failed");
    private static readonly Counter<long> UnknownCounter = Meter.CreateCounter<long>("billing.arrep_refund.unknown");
    private static readonly Counter<long> OverdueCounter = Meter.CreateCounter<long>("billing.arrep_refund.overdue");
    private static readonly Counter<long> RetryCapCounter = Meter.CreateCounter<long>("billing.arrep_refund.retry_cap");
    private static readonly Counter<long> InFlightStaleCounter = Meter.CreateCounter<long>("billing.arrep_refund.in_flight_stale");

    private readonly BillingOptions _billing;
    private readonly ISubscriptionChargeRefundAttemptRepository _attempts;
    private readonly IPlatformMercadoPagoClient _mp;
    private readonly ISubscriptionConstanciaRepository _constancias;
    private readonly IConstanciaTemplateRenderer _template;
    private readonly IConstanciaViewDelivery _viewDelivery;
    private readonly IStoreRepository _stores;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _time;
    private readonly ILogger<ArrepentimientoRefundTracker> _logger;

    public ArrepentimientoRefundTracker(
        IOptions<BillingOptions> billing,
        ISubscriptionChargeRefundAttemptRepository attempts,
        IPlatformMercadoPagoClient mp,
        ISubscriptionConstanciaRepository constancias,
        IConstanciaTemplateRenderer template,
        IConstanciaViewDelivery viewDelivery,
        IStoreRepository stores,
        IUnitOfWork unitOfWork,
        ITenantContext tenant,
        TimeProvider time,
        ILogger<ArrepentimientoRefundTracker> logger)
    {
        _billing = billing.Value;
        _attempts = attempts;
        _mp = mp;
        _constancias = constancias;
        _template = template;
        _viewDelivery = viewDelivery;
        _stores = stores;
        _unitOfWork = unitOfWork;
        _tenant = tenant;
        _time = time;
        _logger = logger;
    }

    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        if (!_billing.ArrepentimientoAutoRefundEnabled)
            return 0;

        var now = _time.GetUtcNow().UtcDateTime;
        var touched = 0;
        Guid? after = null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = await _attempts.ListRefundPendingChargesAsync(after, DefaultBatchSize, cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
                break;

            foreach (var charge in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                after = charge.Id;
                using (_tenant.RunAs(charge.StoreId, "arrepentimiento-auto-refund-store"))
                {
                    if (await SettleChargeAsync(charge, now, cancellationToken).ConfigureAwait(false))
                        touched++;
                }
            }

            if (batch.Count < DefaultBatchSize)
                break;
        }

        await EmitOverdueAlertsAsync(now, cancellationToken).ConfigureAwait(false);
        return touched;
    }

    private async Task<bool> SettleChargeAsync(
        SubscriptionCharge charge,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(charge.ProviderPaymentId))
        {
            _logger.LogWarning(
                "Arrepentimiento refund skipped: charge {ChargeId} has no ProviderPaymentId",
                charge.Id);
            return false;
        }

        var attempt = await _attempts.FindByChargeIdAsync(charge.Id, cancellationToken).ConfigureAwait(false);
        if (attempt is null)
        {
            var pendingConstancia = await _constancias
                .FindLatestArrepentimientoForSubscriptionAsync(charge.StoreSubscriptionId, cancellationToken)
                .ConfigureAwait(false);
            attempt = SubscriptionChargeRefundAttempt.CreatePending(
                charge.StoreId,
                charge.Id,
                charge.ProviderPaymentId,
                charge.AmountArs,
                now,
                cancellationRequestId: pendingConstancia?.CancellationRequestId);
            // Data #1218: concurrent sweep → 23505 on IdempotencyKey; reload winner.
            attempt = await _attempts.AddOrGetByIdempotencyKeyAsync(attempt, cancellationToken)
                .ConfigureAwait(false);
        }

        if (attempt.Status == SubscriptionChargeRefundAttemptStatus.Succeeded)
        {
            if (charge.RefundPending)
                await CompleteLocalSettleAsync(charge, attempt, now, cancellationToken).ConfigureAwait(false);
            return false;
        }

        var maxFailures = _billing.ArrepentimientoRefundMaxFailures <= 0
            ? 12
            : _billing.ArrepentimientoRefundMaxFailures;
        if (attempt.Status == SubscriptionChargeRefundAttemptStatus.Failed
            && attempt.FailureCount >= maxFailures)
        {
            RetryCapCounter.Add(1);
            _logger.LogWarning(
                "Arrepentimiento refund retry cap reached attempt={AttemptId} store={StoreId} failures={Failures} max={Max} — ops alert, not re-POSTing",
                attempt.Id,
                attempt.StoreId,
                attempt.FailureCount,
                maxFailures);
            return false;
        }

        if (attempt.Status is SubscriptionChargeRefundAttemptStatus.Pending
            or SubscriptionChargeRefundAttemptStatus.Failed
            or SubscriptionChargeRefundAttemptStatus.Unknown
            or SubscriptionChargeRefundAttemptStatus.Requested)
        {
            // Failed may retry; Requested/Unknown re-POST with the SAME idempotency key only.
            if (attempt.Status != SubscriptionChargeRefundAttemptStatus.Requested)
                attempt.MarkRequested(now);
            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var result = await _mp.RefundPaymentAsync(
                attempt.ProviderPaymentId,
                attempt.AmountArs,
                attempt.IdempotencyKey,
                cancellationToken)
            .ConfigureAwait(false);

        switch (result.Outcome)
        {
            case PlatformRefundOutcome.Succeeded:
            case PlatformRefundOutcome.AlreadyRefunded:
                attempt.MarkSucceeded(result.RefundId ?? "unknown-refund-id", now);
                await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await CompleteLocalSettleAsync(charge, attempt, now, cancellationToken).ConfigureAwait(false);
                SucceededCounter.Add(1);
                return true;

            case PlatformRefundOutcome.Failed:
                attempt.MarkFailed(result.ErrorCode ?? "failed", now);
                await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                FailedCounter.Add(1);
                return true;

            default:
                attempt.MarkUnknown(result.ErrorCode, now);
                await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                UnknownCounter.Add(1);
                if (string.Equals(result.ErrorCode, "mp-list-refunds-unknown-status", StringComparison.Ordinal)
                    || string.Equals(result.ErrorCode, "mp-list-refunds-malformed", StringComparison.Ordinal))
                {
                    _logger.LogError(
                        "Arrepentimiento refund unknown or malformed list-refunds outcome attempt={AttemptId} store={StoreId} error={ErrorCode} — left retryable, FailureCount unchanged",
                        attempt.Id,
                        attempt.StoreId,
                        result.ErrorCode);
                }
                else if (string.Equals(
                             result.ErrorCode,
                             PlatformRefundAmountGuard.InFlightUnknownErrorCode,
                             StringComparison.Ordinal)
                         && IsPastInFlightUnknownLimit(attempt, now))
                {
                    InFlightStaleCounter.Add(1);
                    var limitHours = InFlightUnknownLimitHours();
                    var start = attempt.RequestedAt ?? attempt.CreatedAt;
                    var ageHours = (int)Math.Floor((now - start).TotalHours);
                    _logger.LogWarning(
                        "Arrepentimiento refund in-flight unknown past limit attempt={AttemptId} store={StoreId} ageHours>={Hours} limitHours={Limit} — ops alert, still RefundPending, will retry",
                        attempt.Id,
                        attempt.StoreId,
                        ageHours,
                        limitHours);
                }
                return true;
        }
    }

    private async Task CompleteLocalSettleAsync(
        SubscriptionCharge charge,
        SubscriptionChargeRefundAttempt attempt,
        DateTime now,
        CancellationToken cancellationToken)
    {
        charge.ClearRefundPending(now);
        charge.MarkNcPending(now);

        var stillPending = await _attempts
            .HasOtherRefundPendingAsync(charge.StoreSubscriptionId, charge.Id, cancellationToken)
            .ConfigureAwait(false);
        if (stillPending)
        {
            _logger.LogInformation(
                "Arrepentimiento charge {ChargeId} settled; waiting for remaining RefundPending on subscription {SubscriptionId} before decided constancia",
                charge.Id,
                charge.StoreSubscriptionId);
            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var prior = await _constancias
            .FindLatestArrepentimientoForSubscriptionAsync(charge.StoreSubscriptionId, cancellationToken)
            .ConfigureAwait(false);
        if (prior is null)
        {
            // Keep behaviour: clear pending + warning (Legal #1218 item 4 — tested).
            _logger.LogWarning(
                "Arrepentimiento refund succeeded but no prior constancia for subscription {SubscriptionId}",
                charge.StoreSubscriptionId);
            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var maxVersion = await _constancias
            .GetMaxVersionForCancellationRequestAsync(prior.CancellationRequestId, cancellationToken)
            .ConfigureAwait(false);
        // Idempotent: if a decided version already exists (Version>=2 with decided body), skip insert.
        if (maxVersion >= 2
            && prior.Version >= 2
            && prior.ContentBody.Contains("quedó asentada el", StringComparison.Ordinal))
        {
            await _viewDelivery.MarkAvailableAsync(prior, cancellationToken).ConfigureAwait(false);
            await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var store = await _stores.GetByIdAsync(charge.StoreId, cancellationToken).ConfigureAwait(false);
        var storeName = store?.Name ?? string.Empty;
        var nextVersion = maxVersion + 1;
        var content = _template.Render(new ConstanciaTemplateModel
        {
            TramiteId = prior.TramiteId,
            StoreId = charge.StoreId,
            StoreName = storeName,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = prior.RequestedAt,
            IssuedAtUtc = now,
            DecidedAtUtc = now,
            EffectiveAtUtc = now,
            KindIsBaja = false,
            KindIsArrepentimiento = true,
            IsRefundDecided = true,
            HasDeliveryChannel = false,
        });

        var decided = SubscriptionConstancia.Create(
            charge.StoreId,
            prior.StoreSubscriptionId,
            prior.CancellationRequestId,
            SubscriptionCancelReasons.Arrepentimiento,
            prior.TramiteId,
            requestedAtUtc: prior.RequestedAt,
            contentBody: content,
            templateKey: _template.TemplateKey,
            createdAtUtc: now,
            version: nextVersion,
            decidedAtUtc: now,
            effectiveAtUtc: now);

        await _constancias.AddAsync(decided, cancellationToken).ConfigureAwait(false);
        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _viewDelivery.MarkAvailableAsync(decided, cancellationToken).ConfigureAwait(false);
        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Arrepentimiento decided constancia v{Version} recorded store={StoreId} tramiteLen={TramiteLen} mpRefundIdLen={RefundLen}",
            nextVersion,
            charge.StoreId,
            prior.TramiteId.Length,
            attempt.MpRefundId?.Length ?? 0);
    }

    private int InFlightUnknownLimitHours() =>
        _billing.ArrepentimientoRefundInFlightUnknownHours <= 0
            ? 168
            : _billing.ArrepentimientoRefundInFlightUnknownHours;

    /// <summary>
    /// Age is measured from RequestedAt when set (first MP attempt), otherwise CreatedAt.
    /// No new persisted timestamp — UpdatedAt moves on every sweep.
    /// </summary>
    private bool IsPastInFlightUnknownLimit(SubscriptionChargeRefundAttempt attempt, DateTime now)
    {
        var start = attempt.RequestedAt ?? attempt.CreatedAt;
        return now - start >= TimeSpan.FromHours(InFlightUnknownLimitHours());
    }

    private async Task EmitOverdueAlertsAsync(DateTime now, CancellationToken cancellationToken)
    {
        var hours = _billing.ArrepentimientoRefundDeadlineHours <= 0
            ? 72
            : _billing.ArrepentimientoRefundDeadlineHours;
        var deadline = now.AddHours(-hours);
        Guid? after = null;
        while (true)
        {
            var batch = await _attempts.ListOverdueAsync(deadline, after, DefaultBatchSize, cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
                break;
            foreach (var row in batch)
            {
                after = row.Id;
                OverdueCounter.Add(1);
                _logger.LogWarning(
                    "Arrepentimiento refund overdue attempt={AttemptId} store={StoreId} status={Status} failures={Failures} ageHours>={Hours}",
                    row.Id,
                    row.StoreId,
                    row.Status,
                    row.FailureCount,
                    hours);
            }
            if (batch.Count < DefaultBatchSize)
                break;
        }
    }
}
