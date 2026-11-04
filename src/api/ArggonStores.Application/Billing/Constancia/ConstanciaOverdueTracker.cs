using System.Diagnostics.Metrics;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

public sealed class ConstanciaOverdueTracker : IConstanciaOverdueTracker
{
    public const string PlatformSweepReason = "constancia-overdue-72h-sweep";
    public const string MeterName = "ArggonStores.Billing.Constancia";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> OverdueAlertCounter =
        Meter.CreateCounter<long>("billing.constancia.overdue_alert");

    private readonly BillingOptions _billing;
    private readonly ISubscriptionConstanciaRepository _constancias;
    private readonly ISubscriptionConstanciaDeliveryRepository _deliveries;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _time;
    private readonly ILogger<ConstanciaOverdueTracker> _logger;

    public ConstanciaOverdueTracker(
        IOptions<BillingOptions> billing,
        ISubscriptionConstanciaRepository constancias,
        ISubscriptionConstanciaDeliveryRepository deliveries,
        IStoreSubscriptionRepository subscriptions,
        IUnitOfWork unitOfWork,
        ITenantContext tenant,
        TimeProvider time,
        ILogger<ConstanciaOverdueTracker> logger)
    {
        _billing = billing.Value;
        _constancias = constancias;
        _deliveries = deliveries;
        _subscriptions = subscriptions;
        _unitOfWork = unitOfWork;
        _tenant = tenant;
        _time = time;
        _logger = logger;
    }

    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        if (!_billing.SubscriptionsEnabled)
            return 0;

        var now = _time.GetUtcNow().UtcDateTime;
        var alerted = 0;
        Guid? afterId = null;
        const int batchSize = 100;

        while (!cancellationToken.IsCancellationRequested)
        {
            // Caller (ConstanciaOverdueService) must wrap SweepAsync in RunAsPlatform so
            // ListOverduePendingAsync sees every store (ADR-0008 / Security #1019 allowlist).
            IReadOnlyList<SubscriptionConstancia> page =
                await _constancias.ListOverduePendingAsync(now, afterId, batchSize, cancellationToken);

            if (page.Count == 0)
                break;

            foreach (var row in page)
            {
                cancellationToken.ThrowIfCancellationRequested();
                afterId = row.Id;

                var wrote = await _unitOfWork.ExecuteInTransactionAsync(
                    async ct =>
                    {
                        using (_tenant.RunAs(row.StoreId, "constancia-overdue-72h-store"))
                        {
                            // Re-check under store tenant: still pending and no prior overdue event.
                            var current = await _constancias.FindByTramiteIdAsync(row.TramiteId, ct);
                            if (current is null
                                || current.DueByAt > now
                                || await _deliveries.HasDeliveredAsync(current.Id, current.StoreId, SubscriptionConstanciaDelivery.MessageTypeConstancia, ct))
                                return false;

                            var already = await _subscriptions.HasEventWithReasonAsync(
                                current.StoreSubscriptionId,
                                StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h,
                                current.TramiteId,
                                ct);
                            if (already)
                                return false;

                            // QA L1: production caller for derived delivery status (create-time column stays Pending).
                            var derivedStatus = await _deliveries.GetDerivedDeliveryStatusAsync(
                                current.Id,
                                current.StoreId,
                                ct,
                                SubscriptionConstanciaDelivery.MessageTypeConstancia);

                            // Not a status transition (L1): mirror trial-reminder from==to current.
                            var sub = await _subscriptions.GetByStoreIdAsync(current.StoreId, ct);
                            var status = sub?.Status ?? Domain.Enums.SubscriptionStatus.Cancelled;
                            var evt = StoreSubscriptionEvent.Create(
                                current.StoreId,
                                current.StoreSubscriptionId,
                                fromStatus: status,
                                toStatus: status,
                                reason: StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h,
                                utcNow: now,
                                providerReference: current.TramiteId,
                                payloadDigest: $"dueBy={current.DueByAt:O};channel={current.Channel};derived={derivedStatus}");
                            await _subscriptions.AddEventAsync(evt, ct);
                            await _unitOfWork.SaveChangesAsync(ct);
                            return true;
                        }
                    },
                    cancellationToken);

                if (!wrote)
                    continue;

                alerted++;
                OverdueAlertCounter.Add(
                    1,
                    new KeyValuePair<string, object?>("kind", row.Kind));
                _logger.LogWarning(
                    "Constancia overdue 72h alert store={StoreId} kind={Kind} tramiteLen={TramiteLen} dueBy={DueBy:O} channel={Channel} constanciaId={ConstanciaId}",
                    row.StoreId,
                    row.Kind,
                    row.TramiteId.Length,
                    row.DueByAt,
                    row.Channel,
                    row.Id);
            }

            if (page.Count < batchSize)
                break;
        }

        return alerted;
    }
}
