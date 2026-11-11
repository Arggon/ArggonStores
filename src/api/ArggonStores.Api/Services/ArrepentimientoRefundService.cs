using ArggonStores.Application.Billing;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.Services;

/// <summary>#1210 BackgroundService for automatic arrepentimiento MP refunds (flag default off).</summary>
public sealed class ArrepentimientoRefundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ArrepentimientoRefundService> _logger;
    private readonly TimeProvider _time;

    public ArrepentimientoRefundService(
        IServiceScopeFactory scopeFactory,
        ILogger<ArrepentimientoRefundService> logger,
        TimeProvider? time = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Stagger startup; period matches other billing sweeps (~5 min).
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var billing = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<BillingOptions>>().Value;
                if (!billing.ArrepentimientoAutoRefundEnabled)
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken).ConfigureAwait(false);
                    continue;
                }

                var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                var tracker = scope.ServiceProvider.GetRequiredService<IArrepentimientoRefundTracker>();
                using (tenant.RunAsPlatform(ArrepentimientoRefundTracker.PlatformSweepReason))
                {
                    var touched = await tracker.SweepAsync(stoppingToken).ConfigureAwait(false);
                    if (touched > 0)
                    {
                        _logger.LogInformation(
                            "Arrepentimiento refund sweep touched {Touched} charge(s) at {At:o}",
                            touched,
                            _time.GetUtcNow().UtcDateTime);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Arrepentimiento refund sweep failed");
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken).ConfigureAwait(false);
        }
    }
}
