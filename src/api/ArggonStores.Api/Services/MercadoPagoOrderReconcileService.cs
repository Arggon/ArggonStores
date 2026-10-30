using System.Diagnostics.Metrics;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #748b hosted sweep: list stores with MP credentials under allowlisted
/// platform reason <c>mp-order-reconcile-candidate-sweep</c> (StoreId only), then per-store
/// <c>RunAs</c> + <see cref="IMercadoPagoOrderReconciler"/>. Tenant filters stay on.
/// Expired stock reservations leave PendingPayment via <see cref="OrderReservationExpiryService"/>
/// (status → Cancelled), so they are not searched in the lookback.
/// </summary>
public sealed class MercadoPagoOrderReconcileService : BackgroundService
{
    private static readonly Meter Meter = new("ArggonStores.MercadoPago.Reconcile", "1.0.0");
    private static readonly Counter<long> SweepCounter = Meter.CreateCounter<long>("mp.reconcile.sweep");

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<ReconcileOptions> _options;
    private readonly ILogger<MercadoPagoOrderReconcileService> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _initialDelay;

    public MercadoPagoOrderReconcileService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<ReconcileOptions> options,
        ILogger<MercadoPagoOrderReconcileService> logger,
        TimeProvider? timeProvider = null,
        TimeSpan? initialDelay = null)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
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
            IReadOnlyList<Guid> storeIds;
            using (var listScope = _scopeFactory.CreateScope())
            {
                var tenant = listScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform(MercadoPagoOrderReconciler.PlatformCandidateReason))
                {
                    var db = listScope.ServiceProvider.GetRequiredService<PosDbContext>();
                    // StoreId only — never load tokens under platform scope (design-748 §5.1).
                    storeIds = await db.StoreSettings
                        .AsNoTracking()
                        .Where(s => s.MercadoPagoEnabled == true
                            && s.MercadoPagoAccessTokenEncrypted != null
                            && s.MercadoPagoAccessTokenEncrypted != "")
                        .Select(s => s.StoreId)
                        .ToListAsync(stoppingToken);
                }
            }

            foreach (var storeId in storeIds)
            {
                stoppingToken.ThrowIfCancellationRequested();
                using var storeScope = _scopeFactory.CreateScope();
                var tenant = storeScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAs(storeId, MercadoPagoOrderReconciler.StoreReason))
                {
                    var reconciler = storeScope.ServiceProvider.GetRequiredService<IMercadoPagoOrderReconciler>();
                    await reconciler.ReconcileStoreAsync(storeId, opts, correlationId, stoppingToken);
                }
            }

            SweepCounter.Add(1, new KeyValuePair<string, object?>("result", "ok"));
            _logger.LogInformation(
                "MP reconcile sweep {CorrelationId} finished for {StoreCount} store(s) dryRun={DryRun}",
                correlationId, storeIds.Count, opts.DryRun);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            SweepCounter.Add(1, new KeyValuePair<string, object?>("result", "error"));
            _logger.LogError(ex, "MP reconcile sweep {CorrelationId} failed", correlationId);
        }
    }
}
