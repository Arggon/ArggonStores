using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #745 B2: 72h art. 10 ter constancia overdue tracker (BackgroundService, not Hangfire).
/// Gated by <see cref="BillingOptions.SubscriptionsEnabled"/>. Platform sweep under
/// <c>RunAsPlatform</c>; per-row alert writes run under <c>RunAs(storeId)</c> inside the tracker.
/// No external notify — audit event + structured warning/metric only (delivery waits on #1005).
/// </summary>
public sealed class ConstanciaOverdueService : BackgroundService
{
    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ConstanciaOverdueService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public ConstanciaOverdueService(
        IServiceScopeFactory scopeFactory,
        ILogger<ConstanciaOverdueService> logger,
        TimeSpan? initialDelay = null,
        TimeSpan? period = null,
        TimeProvider? timeProvider = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _initialDelay = initialDelay ?? DefaultInitialDelay;
        _period = period ?? DefaultPeriod;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation(
                "Constancia overdue service started (period: {Period})",
                _period);

            await Task.Delay(_initialDelay, _timeProvider, stoppingToken);

            using var timer = new PeriodicTimer(_period, _timeProvider);

            do
            {
                await SweepAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "Constancia overdue service stopped");
        }
    }

    /// <summary>One sweep cycle (also used by tests).</summary>
    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var options = scope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
            if (!options.SubscriptionsEnabled)
                return;

            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var tracker = scope.ServiceProvider.GetRequiredService<IConstanciaOverdueTracker>();
            using (tenant.RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason))
            {
                var alerted = await tracker.SweepAsync(stoppingToken);
                if (alerted > 0)
                {
                    _logger.LogWarning(
                        "Constancia overdue sweep recorded {Alerted} alert(s)",
                        alerted);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Constancia overdue sweep failed");
        }
    }
}
