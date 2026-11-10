using ArggonStores.Application.Email;
using Microsoft.EntityFrameworkCore;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Reviewer M1 / Legal item 3: within 24h, re-poll Unknown ACS operations (no re-send)
/// and retry Failed / no-email acuse sends under a new idempotency key (Architect H8).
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
        if (!_billing.AcuseEmailDeliveryEnabled)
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
                        && !await _deliveries.HasDeliveredAsync(
                                constancia.Id, constancia.StoreId,
                                SubscriptionConstanciaDelivery.MessageTypeAcuse, cancellationToken)
                            .ConfigureAwait(false))
                    {
                        var row = SubscriptionConstanciaDelivery.Create(
                            constancia.Id,
                            constancia.StoreId,
                            SubscriptionConstanciaDelivery.ChannelEmail,
                            SubscriptionConstanciaDelivery.OutcomeDelivered,
                            now,
                            SubscriptionConstanciaDelivery.MessageTypeAcuse,
                            record.Id);
                        await _deliveries.TryAddAsync(row, cancellationToken).ConfigureAwait(false);
                    }

                    touched++;
                    EmailMetrics.RecordSucceeded(EmailConstanciaDelivery.MessageType);
                }
                else if (!probe.Ambiguous && !string.IsNullOrWhiteSpace(probe.Error))
                {
                    record.ApplyOutcome(EmailSendRecord.StatusFailed, now, record.ProviderMessageId, "acs-failed");
                    await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    touched++;
                }
            }
        }

        // Reviewer N2 / optional QA: Unknown with no operation id → mark Failed so retry path picks them up.
        var stranded = await _sends.ListUnknownWithoutOperationIdAsync(
            EmailConstanciaDelivery.MessageType, notBefore, take: 100, cancellationToken)
            .ConfigureAwait(false);
        foreach (var record in stranded)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (_tenant.RunAs(record.StoreId, "email-acuse-24h-reconcile-store"))
            {
                record.ApplyOutcome(EmailSendRecord.StatusFailed, now, null, "start-failed");
                await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                touched++;
            }
        }

        // Security P3 / Reviewer L-b: alert once per window slice [now-48h, now-24h) — no forever re-alert.
        var staleFloor = notBefore - EmailConstanciaDelivery.RetryWindow; // now-48h
        var staleUnknown = await _sends.ListStaleUnknownWithOperationIdAsync(
            EmailConstanciaDelivery.MessageType,
            olderThanUtc: notBefore,
            notBeforeUtc: staleFloor,
            take: 100,
            cancellationToken)
            .ConfigureAwait(false);
        foreach (var record in staleUnknown)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogError(
                "Acuse email Unknown stale past retry window store={StoreId} sendId={SendId} createdAt={CreatedAt:o}",
                record.StoreId,
                record.Id,
                record.CreatedAt);
            EmailMetrics.RecordStaleUnknown(EmailConstanciaDelivery.MessageType);
            touched++;
        }

        var failed = await _sends.ListFailedForRetryAsync(
            EmailConstanciaDelivery.MessageType, notBefore, take: 100, cancellationToken)
            .ConfigureAwait(false);

        var retriedTramites = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in failed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!AcuseEmailTemplates.TryParseTramiteId(record.IdempotencyKey, out var tramiteKey))
                continue;
            if (!retriedTramites.Add(tramiteKey))
                continue; // one retry attempt per tramite per sweep

            // Reviewer L-n1: Failed-retry under RunAs(store), matching Unknown loop / ADR-0008.
            using (_tenant.RunAs(record.StoreId, "email-acuse-24h-retry-store"))
            {
                var constancia = await FindConstanciaForKeyAsync(record.IdempotencyKey, cancellationToken)
                    .ConfigureAwait(false);
                if (constancia is null)
                    continue;
                if (await _deliveries.HasDeliveredAsync(
                        constancia.Id, constancia.StoreId,
                        SubscriptionConstanciaDelivery.MessageTypeAcuse, cancellationToken)
                        .ConfigureAwait(false))
                    continue;

                // DeliverAsync derives a new …:retry-{n} key (Architect H8).
                // QA Low: concurrent sweeps racing the same retry must not abort the sweep.
                try
                {
                    await _delivery.DeliverAsync(constancia, cancellationToken).ConfigureAwait(false);
                    touched++;
                }
                catch (DbUpdateException ex) when (IsUniqueViolation(ex))
                {
                    _logger.LogInformation(
                        ex,
                        "Acuse retry unique conflict ignored (concurrent sweep) store={StoreId} constanciaId={ConstanciaId}",
                        record.StoreId,
                        constancia.Id);
                }
            }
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
        if (!AcuseEmailTemplates.TryParseTramiteId(idempotencyKey, out var tramiteId))
            return null;
        return await _constancias.FindByTramiteIdAsync(tramiteId, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            var prop = e.GetType().GetProperty("SqlState");
            if (prop?.GetValue(e) is string state && state == "23505")
                return true;
        }
        return false;
    }
}
