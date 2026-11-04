using ArggonStores.Application.Email;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Reviewer M1 / Legal item 3: within 24h, re-poll Unknown ACS operations (no re-send)
/// and retry Failed / no-email acuse sends under the same idempotency key.
/// </summary>
public interface IEmailAcuseReconcileTracker
{
    Task<int> SweepAsync(CancellationToken cancellationToken = default);
}

public sealed class EmailAcuseReconcileTracker : IEmailAcuseReconcileTracker
{
    public const string PlatformSweepReason = "email-acuse-24h-reconcile";

    private readonly BillingOptions _billing;
    private readonly IEmailSendRecordRepository _sends;
    private readonly ISubscriptionConstanciaRepository _constancias;
    private readonly IConstanciaDelivery _delivery;
    private readonly IEmailOperationStatusProbe _probe;
    private readonly ISubscriptionConstanciaDeliveryRepository _deliveries;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _time;
    private readonly ILogger<EmailAcuseReconcileTracker> _logger;

    public EmailAcuseReconcileTracker(
        IOptions<BillingOptions> billing,
        IEmailSendRecordRepository sends,
        ISubscriptionConstanciaRepository constancias,
        IConstanciaDelivery delivery,
        IEmailOperationStatusProbe probe,
        ISubscriptionConstanciaDeliveryRepository deliveries,
        IUnitOfWork unitOfWork,
        ITenantContext tenant,
        TimeProvider time,
        ILogger<EmailAcuseReconcileTracker> logger)
    {
        _billing = billing.Value;
        _sends = sends;
        _constancias = constancias;
        _delivery = delivery;
        _probe = probe;
        _deliveries = deliveries;
        _unitOfWork = unitOfWork;
        _tenant = tenant;
        _time = time;
        _logger = logger;
    }

    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        if (!_billing.ConstanciaEmailDeliveryEnabled)
            return 0;

        var now = _time.GetUtcNow().UtcDateTime;
        var notBefore = now - EmailConstanciaDelivery.RetryWindow;
        var touched = 0;

        var unknowns = await _sends.ListUnknownForReconcileAsync(
            EmailConstanciaDelivery.MessageType, notBefore, take: 100, cancellationToken)
            .ConfigureAwait(false);

        foreach (var record in unknowns)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (_tenant.RunAs(record.StoreId, "email-acuse-24h-reconcile-store"))
            {
                var probe = await _probe.ProbeAsync(record.ProviderMessageId!, cancellationToken)
                    .ConfigureAwait(false);
                if (probe.Succeeded)
                {
                    record.ApplyOutcome(EmailSendRecord.StatusSucceeded, now, probe.ProviderMessageId, null);
                    await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                    var constancia = await FindConstanciaForKeyAsync(record.IdempotencyKey, cancellationToken)
                        .ConfigureAwait(false);
                    if (constancia is not null
                        && !await _deliveries.HasDeliveredAsync(constancia.Id, constancia.StoreId, cancellationToken)
                            .ConfigureAwait(false))
                    {
                        var row = SubscriptionConstanciaDelivery.Create(
                            constancia.Id,
                            constancia.StoreId,
                            SubscriptionConstanciaDelivery.ChannelEmail,
                            SubscriptionConstanciaDelivery.OutcomeDelivered,
                            now,
                            record.Id);
                        await _deliveries.AddAsync(row, cancellationToken).ConfigureAwait(false);
                        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    }

                    touched++;
                    EmailMetrics.RecordSucceeded(EmailConstanciaDelivery.MessageType);
                }
                else if (!probe.Ambiguous && !string.IsNullOrWhiteSpace(probe.Error))
                {
                    // Terminal ACS failure on the prior operation — mark Failed for retry path.
                    record.ApplyOutcome(EmailSendRecord.StatusFailed, now, record.ProviderMessageId, "acs-failed");
                    await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    touched++;
                }
                // Still ambiguous: leave Unknown; do not re-send.
            }
        }

        var failed = await _sends.ListFailedForRetryAsync(
            EmailConstanciaDelivery.MessageType, notBefore, take: 100, cancellationToken)
            .ConfigureAwait(false);

        foreach (var record in failed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var constancia = await FindConstanciaForKeyAsync(record.IdempotencyKey, cancellationToken)
                .ConfigureAwait(false);
            if (constancia is null)
                continue;
            if (await _deliveries.HasDeliveredAsync(constancia.Id, constancia.StoreId, cancellationToken)
                    .ConfigureAwait(false))
                continue;

            // DeliverAsync re-enters with same idempotency key (ACS Repeatability-Request-ID).
            await _delivery.DeliverAsync(constancia, cancellationToken).ConfigureAwait(false);
            touched++;
        }

        if (touched > 0)
        {
            _logger.LogInformation(
                "Acuse reconcile/retry touched {Touched} send record(s)",
                touched);
        }

        return touched;
    }

    private async Task<SubscriptionConstancia?> FindConstanciaForKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        // acuse:{tramiteId}:{kind}
        var parts = idempotencyKey.Split(':', 3, StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
            return null;
        var tramiteId = parts[1];
        return await _constancias.FindByTramiteIdAsync(tramiteId, cancellationToken).ConfigureAwait(false);
    }
}
