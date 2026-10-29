using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #973 Slice 4 BackgroundService (not Hangfire). Gated by
/// <see cref="BillingOptions.SubscriptionsEnabled"/>. ADR-0008-ready: platform sweep only
/// lists StoreIds; per-store work runs under <c>RunAs(storeId)</c> (mirrors
/// <see cref="MercadoPagoOAuthTokenRefreshService"/>).
/// </summary>
public sealed class TrialLifecycleGapService : BackgroundService
{
    public const string PlatformSweepReason = "trial-lifecycle-gap-sweep";
    public const string StoreProcessReason = "trial-lifecycle-gap-store";

    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TrialLifecycleGapService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public TrialLifecycleGapService(
        IServiceScopeFactory scopeFactory,
        ILogger<TrialLifecycleGapService> logger,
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
                "Trial lifecycle gap service started (period: {Period})",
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
            _logger.LogDebug(ex, "Trial lifecycle gap service stopped");
        }
    }

    /// <summary>One sweep cycle (also used by tests).</summary>
    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            List<Guid> storeIds;
            DateTime nowUtc;
            using (var sweepScope = _scopeFactory.CreateScope())
            {
                var options = sweepScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (!options.SubscriptionsEnabled)
                    return;

                var tenant = sweepScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform(PlatformSweepReason))
                {
                    var repo = sweepScope.ServiceProvider.GetRequiredService<IStoreSubscriptionRepository>();
                    nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
                    var horizon = options.TrialReminderDaysBeforeEnd is { Length: > 0 } days
                        ? days.Max()
                        : 14;
                    storeIds = (await repo.ListStoreIdsForLifecycleSweepAsync(nowUtc, horizon, stoppingToken))
                        .ToList();
                }
            }

            if (storeIds.Count == 0)
                return;

            _logger.LogInformation("Trial lifecycle gap sweep found {Count} candidate stores", storeIds.Count);

            foreach (var storeId in storeIds)
            {
                stoppingToken.ThrowIfCancellationRequested();
                try
                {
                    using var storeScope = _scopeFactory.CreateScope();
                    var tenant = storeScope.ServiceProvider.GetRequiredService<ITenantContext>();
                    using (tenant.RunAs(storeId, StoreProcessReason))
                    {
                        var processor = storeScope.ServiceProvider.GetRequiredService<ITrialLifecycleGapProcessor>();
                        var tick = _timeProvider.GetUtcNow().UtcDateTime;
                        await processor.ProcessStoreAsync(storeId, tick, stoppingToken);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
                {
                    _logger.LogError(ex, "Trial lifecycle gap failed for store {StoreId}", storeId);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Trial lifecycle gap sweep failed");
        }
    }
}
