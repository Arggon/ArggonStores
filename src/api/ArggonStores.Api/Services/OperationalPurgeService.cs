using ArggonStores.Application.Retention;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// #1003b BackgroundService. Candidate list under allowlisted
/// <c>RunAsPlatform("operational-purge-candidate-sweep")</c>; per-store work under
/// <c>RunAs(storeId, "operational-purge-store")</c>. Never elevates for deletes.
/// </summary>
public sealed class OperationalPurgeService : BackgroundService
{
    public const string PlatformSweepReason = "operational-purge-candidate-sweep";
    public const string StoreProcessReason = "operational-purge-store";

    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OperationalPurgeService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public OperationalPurgeService(
        IServiceScopeFactory scopeFactory,
        ILogger<OperationalPurgeService> logger,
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
            _logger.LogInformation("Operational purge service started (period: {Period})", _period);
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
            _logger.LogDebug(ex, "Operational purge service stopped");
        }
    }

    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            int batchSize;
            int retentionDays;
            using (var optsScope = _scopeFactory.CreateScope())
            {
                var options = optsScope.ServiceProvider.GetRequiredService<IOptions<RetentionOptions>>().Value;
                if (!options.OperationalPurgeEnabled)
                    return;
                batchSize = Math.Clamp(options.PurgeCandidateBatchSize <= 0 ? 200 : options.PurgeCandidateBatchSize, 1, 2000);
                retentionDays = Math.Max(1, options.OperationalPurgeDaysAfterSuspend);
            }

            Guid? afterStoreId = null;
            var total = 0;
            while (!stoppingToken.IsCancellationRequested)
            {
                List<Guid> page;
                using (var sweepScope = _scopeFactory.CreateScope())
                {
                    var options = sweepScope.ServiceProvider.GetRequiredService<IOptions<RetentionOptions>>().Value;
                    if (!options.OperationalPurgeEnabled)
                        return;

                    var tenant = sweepScope.ServiceProvider.GetRequiredService<ITenantContext>();
                    using (tenant.RunAsPlatform(PlatformSweepReason))
                    {
                        var repo = sweepScope.ServiceProvider.GetRequiredService<IOperationalPurgeRepository>();
                        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
                        page = (await repo.ListCandidateStoreIdsAsync(nowUtc, retentionDays, afterStoreId, batchSize, stoppingToken)).ToList();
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
                            var processor = storeScope.ServiceProvider.GetRequiredService<IOperationalPurgeProcessor>();
                            await processor.ProcessStoreAsync(storeId, _timeProvider.GetUtcNow().UtcDateTime, stoppingToken);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
                    {
                        _logger.LogError(ex, "Operational purge failed for store {StoreId}", storeId);
                    }
                }

                if (page.Count < batchSize)
                    break;
                afterStoreId = page[^1];
            }

            if (total > 0)
                _logger.LogInformation("Operational purge sweep finished {Count} candidate stores", total);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Operational purge sweep failed");
        }
    }
}
