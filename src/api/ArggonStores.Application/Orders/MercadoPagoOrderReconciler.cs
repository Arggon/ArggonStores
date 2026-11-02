using System.Diagnostics.Metrics;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Orders;

/// <summary>
/// #748b: per-store MP reconcile. Exactly-once via <c>UpdatePaymentStatusAsync</c>
/// (<c>LockStatusForUpdateAsync</c> + <c>IX_Sales_OrderId</c> + already-Paid as success).
/// Runs only under store-scoped tenancy (no platform elevation, no filter bypass).
/// </summary>
public sealed class MercadoPagoOrderReconciler : IMercadoPagoOrderReconciler
{
    public const string PlatformCandidateReason = "mp-order-reconcile-candidate-sweep";
    public const string StoreReason = "mp-order-reconcile-store";

    private static readonly Meter Meter = new("ArggonStores.MercadoPago.Reconcile", "1.0.0");
    private static readonly Counter<long> OrdersScanned = Meter.CreateCounter<long>("mp.reconcile.orders_scanned");
    private static readonly Counter<long> PaidCounter = Meter.CreateCounter<long>("mp.reconcile.paid");
    private static readonly Counter<long> VerificationRejected = Meter.CreateCounter<long>("mp.reconcile.verification_rejected");
    private static readonly Counter<long> MpErrors = Meter.CreateCounter<long>("mp.reconcile.mp_errors");

    private readonly IOrderRepository _orderRepository;
    private readonly IOrderService _orderService;
    private readonly IMercadoPagoPaymentReader _paymentReader;
    private readonly IMercadoPagoPaymentVerifier _paymentVerifier;
    private readonly ILogger<MercadoPagoOrderReconciler> _logger;
    private readonly TimeProvider _timeProvider;

    public MercadoPagoOrderReconciler(
        IOrderRepository orderRepository,
        IOrderService orderService,
        IMercadoPagoPaymentReader paymentReader,
        IMercadoPagoPaymentVerifier paymentVerifier,
        ILogger<MercadoPagoOrderReconciler> logger,
        TimeProvider? timeProvider = null)
    {
        _orderRepository = orderRepository;
        _orderService = orderService;
        _paymentReader = paymentReader;
        _paymentVerifier = paymentVerifier;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<MercadoPagoOrderReconcileStoreResult> ReconcileStoreAsync(
        Guid storeId,
        ReconcileOptions options,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var maxCreated = now.AddMinutes(-Math.Max(0, options.PendingMinAgeMinutes));
        var minCreated = now.AddDays(-Math.Max(1, options.MaxPendingAgeDays));
        var budget = Math.Max(0, options.PerStoreHttpBudget);
        var pageSize = Math.Clamp(options.PageSize, 1, 100);
        var hardFailures = 0;

        var orderIds = await _orderRepository.ListPendingCardOrderIdsForReconcileAsync(
            storeId, minCreated, maxCreated, take: budget, cancellationToken);

        OrdersScanned.Add(orderIds.Count);
        var paid = 0;
        var rejected = 0;
        var mpErrors = 0;
        var skippedBudget = 0;

        foreach (var orderId in orderIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (budget <= 0)
            {
                skippedBudget += 1;
                _logger.LogInformation(
                    "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: skipped_budget",
                    correlationId, storeId, orderId);
                continue;
            }

            try
            {
                var budgetBox = new BudgetBox(budget);
                var outcome = await ReconcileOrderAsync(
                    storeId, orderId, options, correlationId, pageSize, budgetBox, cancellationToken);
                budget = budgetBox.Remaining;
                switch (outcome)
                {
                    case OrderOutcome.Paid:
                        paid++;
                        PaidCounter.Add(1);
                        break;
                    case OrderOutcome.VerificationRejected:
                        rejected++;
                        VerificationRejected.Add(1);
                        break;
                    case OrderOutcome.SkippedBudget:
                        skippedBudget++;
                        break;
                }
            }
            catch (MercadoPagoRateLimitedException ex)
            {
                mpErrors++;
                MpErrors.Add(1, new KeyValuePair<string, object?>("status", "429"));
                hardFailures++;
                _logger.LogWarning(
                    "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: mp_rate_limited status={StatusCode} retryAfter={RetryAfter}",
                    correlationId, storeId, orderId, ex.StatusCode, ex.RetryAfter);
                var delay = ex.RetryAfter ?? TimeSpan.FromSeconds(1);
                delay = ClampBackoff(delay, hardFailures);
                await Task.Delay(delay, _timeProvider, cancellationToken);
                if (hardFailures >= 3)
                {
                    return Result(orderIds.Count, paid, rejected, mpErrors, skippedBudget, storeSkipped: true);
                }
            }
            catch (HttpRequestException ex)
            {
                mpErrors++;
                MpErrors.Add(1, new KeyValuePair<string, object?>("status", "other"));
                hardFailures++;
                _logger.LogWarning(
                    ex,
                    "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: mp_errors",
                    correlationId, storeId, orderId);
                await Task.Delay(ClampBackoff(TimeSpan.FromSeconds(1), hardFailures), _timeProvider, cancellationToken);
                if (hardFailures >= 3)
                {
                    return Result(orderIds.Count, paid, rejected, mpErrors, skippedBudget, storeSkipped: true);
                }
            }
            catch (MercadoPagoServerException ex)
            {
                mpErrors++;
                MpErrors.Add(1, new KeyValuePair<string, object?>("status", "5xx"));
                hardFailures++;
                _logger.LogWarning(
                    ex,
                    "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: mp_errors status=5xx code={StatusCode}",
                    correlationId, storeId, orderId, ex.StatusCode);
                await Task.Delay(ClampBackoff(TimeSpan.FromSeconds(1), hardFailures), _timeProvider, cancellationToken);
                if (hardFailures >= 3)
                {
                    return Result(orderIds.Count, paid, rejected, mpErrors, skippedBudget, storeSkipped: true);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Per-order isolation: continue other orders. Never kill the host.
                _logger.LogError(
                    ex,
                    "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: unexpected failure",
                    correlationId, storeId, orderId);
            }
        }

        return Result(orderIds.Count, paid, rejected, mpErrors, skippedBudget, storeSkipped: false);
    }

    private async Task<OrderOutcome> ReconcileOrderAsync(
        Guid storeId,
        Guid orderId,
        ReconcileOptions options,
        string correlationId,
        int pageSize,
        BudgetBox budget,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        var sawApproved = false;
        var paidAny = false;
        var rejectedAny = false;
        var dryRunAny = false;
        var paidAfterCancelAny = false;

        while (true)
        {
            if (budget.Remaining <= 0)
            {
                return paidAny
                    ? OrderOutcome.Paid
                    : OrderOutcome.SkippedBudget;
            }

            budget.Remaining--; // search page counts toward HTTP budget
            var page = await _paymentReader.SearchByExternalReferenceAsync(
                storeId, orderId, offset, pageSize, cancellationToken);

            if (page.Results.Count == 0)
            {
                if (offset == 0)
                {
                    _logger.LogInformation(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: mp_not_found",
                        correlationId, storeId, orderId);
                }
                break;
            }

            foreach (var hit in page.Results)
            {
                if (!string.Equals(hit.Status?.Trim(), "approved", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Reversals of an already-paid order stay on the webhook path (#749).
                // For PendingPayment, a refunded/charged_back search hit is not payable here.
                sawApproved = true;

                if (budget.Remaining <= 0)
                {
                    return paidAny
                        ? OrderOutcome.Paid
                        : OrderOutcome.SkippedBudget;
                }

                if (string.IsNullOrWhiteSpace(hit.Id))
                {
                    continue;
                }

                budget.Remaining--; // GET re-fetch counts toward the same per-store HTTP budget (#748 AC)
                var payment = await _paymentReader.GetPaymentAsync(storeId, hit.Id, cancellationToken);
                if (payment is null
                    || !_paymentVerifier.TryMapPaymentStatus(payment.Status, out var mapped)
                    || mapped != PaymentStatus.Paid)
                {
                    _logger.LogInformation(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: not approved after GET",
                        correlationId, storeId, orderId, hit.Id);
                    continue;
                }

                var storeFailure = await _paymentVerifier.VerifyAgainstStoreAsync(
                    storeId, payment, hit.Id, cancellationToken);
                if (storeFailure is not null)
                {
                    _logger.LogWarning(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: verification_rejected ({Reason})",
                        correlationId, storeId, orderId, hit.Id, storeFailure);
                    rejectedAny = true;
                    continue;
                }

                if (!Guid.TryParse(payment.ExternalReference, out var externalOrderId) || externalOrderId != orderId)
                {
                    _logger.LogWarning(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: verification_rejected (external_reference mismatch)",
                        correlationId, storeId, orderId, hit.Id);
                    rejectedAny = true;
                    continue;
                }

                var order = await _orderService.GetOrderEntityByIdAsync(orderId, cancellationToken);
                if (order is null)
                {
                    _logger.LogWarning(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: order missing under tenant scope",
                        correlationId, storeId, orderId);
                    rejectedAny = true;
                    continue;
                }

                var orderFailure = _paymentVerifier.VerifyAgainstOrder(storeId, payment, order);
                if (orderFailure is not null)
                {
                    _logger.LogWarning(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: verification_rejected ({Reason})",
                        correlationId, storeId, orderId, hit.Id, orderFailure);
                    rejectedAny = true;
                    continue;
                }

                // Shared classifier: if this GET looks like a reversal, leave it to webhooks.
                if (_paymentVerifier.ClassifyReversal(payment, order) is not null)
                {
                    _logger.LogInformation(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: reversal left to webhook path",
                        correlationId, storeId, orderId, hit.Id);
                    continue;
                }

                if (options.DryRun)
                {
                    _logger.LogInformation(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: dry_run (would pay)",
                        correlationId, storeId, orderId, hit.Id);
                    dryRunAny = true;
                    continue;
                }

                try
                {
                    // Design §5.3 / #759: every approved id must reach UpdatePaymentStatusAsync.
                    // First pays; later ids record DoubleCharge attention (do not return early).
                    // #1086 L3: log paid only on Pending→Paid; DoubleCharge / already-Paid no-ops
                    // get accurate outcomes (MapStaffOrder exposes AttentionReason on that path).
                    var wasAlreadyPaid = order.Status is EcommerceOrderStatus.Paid
                        or EcommerceOrderStatus.Fulfilled;
                    var dto = await _orderService.UpdatePaymentStatusAsync(
                        orderId, hit.Id, mapped.ToString(), payment.Status, cancellationToken);
                    var outcomeLabel = string.Equals(
                            dto.AttentionReason,
                            nameof(OrderAttentionReason.DoubleCharge),
                            StringComparison.Ordinal)
                        ? "double_charge"
                        : wasAlreadyPaid
                            ? "noop_already_paid"
                            : "paid";
                    _logger.LogInformation(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: {Outcome}",
                        correlationId, storeId, orderId, hit.Id, outcomeLabel);
                    paidAny = true;
                }
                catch (PaymentAfterCancellationException)
                {
                    _logger.LogWarning(
                        "MP reconcile {CorrelationId} store {StoreId} order {OrderId} payment {PaymentId}: paid_after_cancel_flagged",
                        correlationId, storeId, orderId, hit.Id);
                    paidAfterCancelAny = true;
                }
            }

            offset += page.Results.Count;
            if (offset >= page.Total || page.Results.Count < pageSize)
            {
                break;
            }
        }

        if (!sawApproved)
        {
            _logger.LogInformation(
                "MP reconcile {CorrelationId} store {StoreId} order {OrderId}: no approved payment",
                correlationId, storeId, orderId);
        }

        if (paidAny)
        {
            return OrderOutcome.Paid;
        }

        if (paidAfterCancelAny)
        {
            return OrderOutcome.PaidAfterCancel;
        }

        if (dryRunAny)
        {
            return OrderOutcome.DryRun;
        }

        if (rejectedAny)
        {
            return OrderOutcome.VerificationRejected;
        }

        return OrderOutcome.Noop;
    }

    private static TimeSpan ClampBackoff(TimeSpan proposed, int hardFailures)
    {
        var exp = TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, Math.Max(0, hardFailures - 1))));
        var chosen = proposed > exp ? proposed : exp;
        if (chosen < TimeSpan.FromSeconds(1))
        {
            chosen = TimeSpan.FromSeconds(1);
        }

        if (chosen > TimeSpan.FromSeconds(60))
        {
            chosen = TimeSpan.FromSeconds(60);
        }

        return chosen;
    }

    private static MercadoPagoOrderReconcileStoreResult Result(
        int scanned, int paid, int rejected, int mpErrors, int skippedBudget, bool storeSkipped) => new()
        {
            OrdersScanned = scanned,
            Paid = paid,
            VerificationRejected = rejected,
            MpErrors = mpErrors,
            SkippedBudget = skippedBudget,
            StoreSkippedAfterFailures = storeSkipped,
        };

    private sealed class BudgetBox(int remaining)
    {
        public int Remaining { get; set; } = remaining;
    }

    private enum OrderOutcome
    {
        Noop,
        Paid,
        VerificationRejected,
        SkippedBudget,
        DryRun,
        PaidAfterCancel,
    }
}
