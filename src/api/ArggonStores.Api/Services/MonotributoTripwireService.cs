using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #974 daily monotributo tripwire BackgroundService (flag default off).
/// Alert + audit only — no tax filings / category changes / charge blocks.
/// </summary>
public sealed class MonotributoTripwireService : BackgroundService
{
    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(7);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MonotributoTripwireService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public MonotributoTripwireService(
        IServiceScopeFactory scopeFactory,
        ILogger<MonotributoTripwireService> logger,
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
            _logger.LogInformation("Monotributo tripwire service started (period: {Period})", _period);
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
            _logger.LogDebug(ex, "Monotributo tripwire service stopped");
        }
    }

    /// <summary>One sweep cycle (also used by tests).</summary>
    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var options = scope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
            if (!options.MonotributoTripwireEnabled)
                return;

            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var tracker = scope.ServiceProvider.GetRequiredService<IMonotributoTripwireTracker>();
            using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
            {
                var written = await tracker.SweepAsync(stoppingToken);
                if (written > 0)
                {
                    _logger.LogWarning(
                        "Monotributo tripwire sweep wrote {Written} audit alert(s) at {At:o}",
                        written,
                        _timeProvider.GetUtcNow().UtcDateTime);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Monotributo tripwire sweep failed");
        }
    }
}
