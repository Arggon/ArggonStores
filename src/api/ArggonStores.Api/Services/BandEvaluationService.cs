using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #973 Slice 5 daily band job. Gated by <see cref="BillingOptions.SubscriptionsEnabled"/>.
/// Platform keyset sweep; per-store work under <c>RunAs(storeId)</c>.
/// </summary>
public sealed class BandEvaluationService : BackgroundService
{
    public const string PlatformSweepReason = "band-evaluation-sweep";
    public const string StoreProcessReason = "band-evaluation-store";

    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BandEvaluationService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public BandEvaluationService(
        IServiceScopeFactory scopeFactory,
        ILogger<BandEvaluationService> logger,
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
            _logger.LogInformation("Band evaluation service started (period: {Period})", _period);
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
            _logger.LogDebug(ex, "Band evaluation service stopped");
        }
    }

    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            int batchSize;
            using (var optsScope = _scopeFactory.CreateScope())
            {
                var options = optsScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (!options.SubscriptionsEnabled)
                    return;
                batchSize = Math.Clamp(options.BandJobBatchSize <= 0 ? 500 : options.BandJobBatchSize, 1, 2000);
            }

            Guid? afterStoreId = null;
            var total = 0;
            while (!stoppingToken.IsCancellationRequested)
            {
                List<Guid> page;
                using (var sweepScope = _scopeFactory.CreateScope())
                {
                    var options = sweepScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                    if (!options.SubscriptionsEnabled)
                        return;
                    var tenant = sweepScope.ServiceProvider.GetRequiredService<ITenantContext>();
                    using (tenant.RunAsPlatform(PlatformSweepReason))
                    {
                        var repo = sweepScope.ServiceProvider.GetRequiredService<IStoreSubscriptionRepository>();
                        page = (await repo.ListStoreIdsForBandSweepAsync(afterStoreId, batchSize, stoppingToken))
                            .ToList();
                    }
                }

                if (page.Count == 0)
                    break;

                total += page.Count;
                foreach (var storeId in page)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    try
                    {
                        using var storeScope = _scopeFactory.CreateScope();
                        var tenant = storeScope.ServiceProvider.GetRequiredService<ITenantContext>();
                        using (tenant.RunAs(storeId, StoreProcessReason))
                        {
                            var processor = storeScope.ServiceProvider
                                .GetRequiredService<IBandEvaluationProcessor>();
                            var tick = _timeProvider.GetUtcNow().UtcDateTime;
                            await processor.ProcessStoreAsync(storeId, tick, cancellationToken: stoppingToken);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
                    {
                        _logger.LogError(ex, "Band evaluation failed for store {StoreId}", storeId);
                    }
                }

                if (page.Count < batchSize)
                    break;
                afterStoreId = page[^1];
            }

            if (total > 0)
                _logger.LogInformation("Band evaluation sweep finished {Count} candidate stores", total);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Band evaluation sweep failed");
        }
    }
}
