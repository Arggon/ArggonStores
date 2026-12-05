using System.Diagnostics.Metrics;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

public sealed class MercadoPagoOrderReconcileService : BackgroundService
{
    public const string MeterName = "ArggonStores.MercadoPago.Reconcile";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> SweepCounter = Meter.CreateCounter<long>("mp.reconcile.sweep");
    private static readonly Counter<long> CandidatesFound = Meter.CreateCounter<long>("mp.reconcile.candidates_found");
    private static readonly Counter<long> Reconciled = Meter.CreateCounter<long>("mp.reconcile.reconciled");
    private static readonly Counter<long> Failed = Meter.CreateCounter<long>("mp.reconcile.failed");
    private static readonly Gauge<long> PendingEligibleGauge = Meter.CreateGauge<long>("mp.reconcile.pending_eligible_gauge");
    private static readonly Gauge<long> LastSweepUnixGauge = Meter.CreateGauge<long>("mp.reconcile.last_sweep_unix");

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<ReconcileOptions> _options;
    private readonly ILogger<MercadoPagoOrderReconcileService> _logger;
    private readonly IMercadoPagoReconcileSweepLock _sweepLock;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _initialDelay;

    public MercadoPagoOrderReconcileService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<ReconcileOptions> options,
        ILogger<MercadoPagoOrderReconcileService> logger,
        IMercadoPagoReconcileSweepLock sweepLock,
        TimeProvider? timeProvider = null,
        TimeSpan? initialDelay = null)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
        _sweepLock = sweepLock;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _initialDelay = initialDelay ?? TimeSpan.FromSeconds(Math.Max(0, options.CurrentValue.InitialDelaySeconds));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(_initialDelay, _timeProvider, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                var opts = _options.CurrentValue;
                if (opts.Enabled)
                {
                    var jitterMs = Random.Shared.Next(0, 3_000);
                    if (jitterMs > 0)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(jitterMs), _timeProvider, stoppingToken);
                    }

                    await SweepAsync(stoppingToken);
                }

                var period = TimeSpan.FromMinutes(Math.Max(1, opts.PeriodMinutes));
                await Task.Delay(period, _timeProvider, stoppingToken);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "MercadoPago order reconcile service stopped");
        }
    }

    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        var correlationId = Guid.NewGuid().ToString("N");
        var opts = _options.CurrentValue;
        try
        {
            await using var lease = await _sweepLock.TryAcquireAsync(stoppingToken);
            if (lease is null)
            {
                _logger.LogInformation(
                    "MP reconcile sweep {CorrelationId} skipped: another replica holds the advisory lease",
                    correlationId);
                return;
            }

            IReadOnlyList<Guid> storeIds;
            using (var listScope = _scopeFactory.CreateScope())
            {
                var tenant = listScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform(MercadoPagoOrderReconciler.PlatformCandidateReason))
                {
                    var db = listScope.ServiceProvider.GetRequiredService<PosDbContext>();
                    storeIds = await db.StoreSettings
                        .AsNoTracking()
                        .Where(s => s.MercadoPagoEnabled == true
                            && s.MercadoPagoAccessTokenEncrypted != null
                            && s.MercadoPagoAccessTokenEncrypted != "")
                        .Select(s => s.StoreId)
                        .ToListAsync(stoppingToken);
                }
            }

            var candidates = 0;
            var reconciled = 0;
            var failed = 0;

            foreach (var storeId in storeIds)
            {
                stoppingToken.ThrowIfCancellationRequested();
                using var storeScope = _scopeFactory.CreateScope();
                var tenant = storeScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAs(storeId, MercadoPagoOrderReconciler.StoreReason))
                {
                    var reconciler = storeScope.ServiceProvider.GetRequiredService<IMercadoPagoOrderReconciler>();
                    var result = await reconciler.ReconcileStoreAsync(storeId, opts, correlationId, stoppingToken);
                    candidates += result.OrdersScanned;
                    reconciled += result.Paid;
                    failed += result.VerificationRejected + result.MpErrors;
                    if (result.StoreSkippedAfterFailures)
                    {
                        failed += 1;
                    }
                }
            }

            CandidatesFound.Add(candidates);
            Reconciled.Add(reconciled);
            Failed.Add(failed);
            PendingEligibleGauge.Record(candidates);
            LastSweepUnixGauge.Record(_timeProvider.GetUtcNow().ToUnixTimeSeconds());

            SweepCounter.Add(1, new KeyValuePair<string, object?>("result", "ok"));
            await RecordAsync(
                (stateStore, ct) => stateStore.RecordOkAsync(
                    _timeProvider.GetUtcNow().UtcDateTime,
                    MercadoPagoReconcileAlertRules.MadeNoProgress(candidates, reconciled, failed),
                    ct),
                correlationId,
                stoppingToken);
            _logger.LogInformation(
                "MP reconcile sweep {CorrelationId} finished for {StoreCount} store(s) candidates={Candidates} reconciled={Reconciled} failed={Failed} dryRun={DryRun}",
                correlationId, storeIds.Count, candidates, reconciled, failed, opts.DryRun);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            SweepCounter.Add(1, new KeyValuePair<string, object?>("result", "error"));
            Failed.Add(1, new KeyValuePair<string, object?>("reason", "sweep"));
            _logger.LogError(ex, "MP reconcile sweep {CorrelationId} failed", correlationId);
            await RecordAsync(
                (stateStore, ct) => stateStore.RecordErrorAsync(_timeProvider.GetUtcNow().UtcDateTime, ct),
                correlationId,
                stoppingToken);
        }
    }

    private async Task RecordAsync(
        Func<IMercadoPagoReconcileStateStore, CancellationToken, Task> record,
        string correlationId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stateScope = _scopeFactory.CreateScope();
            await record(stateScope.ServiceProvider.GetRequiredService<IMercadoPagoReconcileStateStore>(), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "MP reconcile sweep {CorrelationId} could not record its state", correlationId);
        }
    }
}
