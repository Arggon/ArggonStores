using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #1005b: 24h acuse Unknown reconcile + Failed retry (BackgroundService).
/// Gated by <see cref="BillingOptions.ConstanciaEmailDeliveryEnabled"/>.
/// </summary>
public sealed class EmailAcuseReconcileService : BackgroundService
{
    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailAcuseReconcileService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public EmailAcuseReconcileService(
        IServiceScopeFactory scopeFactory,
        ILogger<EmailAcuseReconcileService> logger,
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
            _logger.LogInformation("Acuse reconcile service started (period: {Period})", _period);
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
            _logger.LogDebug(ex, "Acuse reconcile service stopped");
        }
    }

    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var options = scope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
            if (!options.ConstanciaEmailDeliveryEnabled)
                return;

            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var tracker = scope.ServiceProvider.GetRequiredService<IEmailAcuseReconcileTracker>();
            using (tenant.RunAsPlatform(EmailAcuseReconcileTracker.PlatformSweepReason))
            {
                await tracker.SweepAsync(stoppingToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(
                "Acuse reconcile sweep failed exceptionType={ExceptionType} exceptionCode={ExceptionCode}",
                ex.GetType().FullName,
                (ex.Data["SqlState"] ?? ex.HResult).ToString());
        }
    }
}
