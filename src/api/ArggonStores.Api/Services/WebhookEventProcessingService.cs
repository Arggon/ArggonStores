using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.Services;

public class WebhookEventProcessingService : BackgroundService
{
    private const int DefaultBatchSize = 10;
    private const int DefaultMaxAttempts = 10;
    private const int DefaultRetentionDays = 30;

    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan DefaultLeaseDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultBaseBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultMaxBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DefaultRetentionCheckInterval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WebhookEventProcessingService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _pollInterval;
    private readonly TimeSpan _leaseDuration;
    private readonly TimeSpan _baseBackoff;
    private readonly TimeSpan _maxBackoff;
    private readonly TimeSpan _retentionCheckInterval;
    private readonly int _batchSize;
    private readonly int _maxAttempts;
    private readonly int _retentionDays;
    private DateTime _lastRetentionSweepUtc = DateTime.MinValue;

    public WebhookEventProcessingService(
        IServiceScopeFactory scopeFactory,
        ILogger<WebhookEventProcessingService> logger,
        TimeSpan? initialDelay = null,
        TimeSpan? pollInterval = null,
        TimeSpan? leaseDuration = null,
        TimeSpan? baseBackoff = null,
        TimeSpan? maxBackoff = null,
        TimeSpan? retentionCheckInterval = null,
        int? batchSize = null,
        int? maxAttempts = null,
        int? retentionDays = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _initialDelay = initialDelay ?? DefaultInitialDelay;
        _pollInterval = pollInterval ?? DefaultPollInterval;
        _leaseDuration = leaseDuration ?? DefaultLeaseDuration;
        _baseBackoff = baseBackoff ?? DefaultBaseBackoff;
        _maxBackoff = maxBackoff ?? DefaultMaxBackoff;
        _retentionCheckInterval = retentionCheckInterval ?? DefaultRetentionCheckInterval;
        _batchSize = batchSize ?? DefaultBatchSize;
        _maxAttempts = maxAttempts ?? DefaultMaxAttempts;
        _retentionDays = retentionDays ?? DefaultRetentionDays;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation(
                "Webhook event processing service started (poll interval: {PollInterval}, batch size: {BatchSize}, max attempts: {MaxAttempts}, retention days: {RetentionDays}).",
                _pollInterval, _batchSize, _maxAttempts, _retentionDays);

            await Task.Delay(_initialDelay, stoppingToken);

            using var timer = new PeriodicTimer(_pollInterval);

            do
            {
                await ProcessPendingBatchAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "Webhook event processing service stopped");
        }
    }

    public async Task ProcessPendingBatchAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Architect M1 / ADR-0008: claim in one platform scope, then a fresh DI scope
            // (new PosDbContext + ITenantContext) per event — never flip RunAs across stores
            // on one context.
            IReadOnlyList<WebhookEvent> claimedEvents;
            using (var claimScope = _scopeFactory.CreateScope())
            {
                var tenant = claimScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform("webhook-claim-pending"))
                {
                    var repository = claimScope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
                    claimedEvents = await repository.ClaimPendingAsync(
                        _batchSize, DateTime.UtcNow, _leaseDuration, stoppingToken);
                }
            }

            if (claimedEvents.Count == 0)
            {
                return;
            }

            _logger.LogInformation("Claimed {Count} webhook events for processing", claimedEvents.Count);

            foreach (var webhookEvent in claimedEvents)
            {
                stoppingToken.ThrowIfCancellationRequested();
                using var eventScope = _scopeFactory.CreateScope();
                var tenant = eventScope.ServiceProvider.GetRequiredService<ITenantContext>();
                var repository = eventScope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
                var processor = eventScope.ServiceProvider.GetRequiredService<IWebhookEventProcessor>();
                using (webhookEvent.StoreId is Guid eventStoreId
                    ? tenant.RunAs(eventStoreId, "webhook-process-event")
                    : tenant.RunAsPlatform("webhook-process-event-no-store"))
                {
                    await ProcessClaimedEventAsync(webhookEvent, processor, repository, stoppingToken);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to process a batch of pending webhook events");
        }
        finally
        {
            await PurgeAgedProcessedEventsAsync(stoppingToken);
        }
    }

    private async Task ProcessClaimedEventAsync(
        WebhookEvent webhookEvent,
        IWebhookEventProcessor processor,
        IWebhookEventRepository repository,
        CancellationToken stoppingToken)
    {
        var result = await processor.ProcessAsync(webhookEvent, stoppingToken);

        if (result.Succeeded)
        {
            _logger.LogInformation(
                "Webhook event {ProviderReference} processed",
                webhookEvent.ProviderReference);
            return;
        }

        if (!result.IsRetryableFailure)
        {
            _logger.LogWarning(
                "Dead-lettered {ProviderReference}: {Error}",
                webhookEvent.ProviderReference,
                result.Error);
            return;
        }

        var newRetryCount = webhookEvent.RetryCount + 1;
        if (newRetryCount >= _maxAttempts)
        {
            webhookEvent.MarkFailed($"Exceeded max attempts ({_maxAttempts}): {result.Error}");
            await repository.SaveOutcomeAsync(webhookEvent, stoppingToken);
            _logger.LogWarning(
                "Dead-lettered {ProviderReference} after exceeding max attempts ({MaxAttempts})",
                webhookEvent.ProviderReference,
                _maxAttempts);
            return;
        }

        var jitterMilliseconds = ComputeFullJitterMilliseconds(newRetryCount);
        var nextRetryAt = DateTime.UtcNow.AddMilliseconds(Math.Max(jitterMilliseconds, 1));
        webhookEvent.ScheduleRetry(newRetryCount, nextRetryAt, result.Error ?? "Unknown retryable failure.");
        await repository.SaveOutcomeAsync(webhookEvent, stoppingToken);
        _logger.LogWarning(
            "Retry scheduled for {ProviderReference} attempt {RetryCount} next at {NextRetryAt}",
            webhookEvent.ProviderReference,
            newRetryCount,
            nextRetryAt);
    }

    private async Task PurgeAgedProcessedEventsAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (DateTime.UtcNow - _lastRetentionSweepUtc < _retentionCheckInterval)
            {
                return;
            }

            _lastRetentionSweepUtc = DateTime.UtcNow;

            using var scope = _scopeFactory.CreateScope();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>()
                .RunAsPlatform("webhook-purge-aged-processed"))
            {
                var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
                var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);
                var purged = await repository.DeleteProcessedOlderThanAsync(cutoff, stoppingToken);

                if (purged > 0)
                {
                    _logger.LogInformation("Purged {Count} processed webhook events", purged);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to purge aged processed webhook events");
        }
    }

    private long ComputeFullJitterMilliseconds(int retryCount)
    {
        var exponentialMilliseconds = _baseBackoff.TotalMilliseconds * Math.Pow(2, retryCount);
        var cappedMilliseconds = Math.Min(exponentialMilliseconds, _maxBackoff.TotalMilliseconds);
        return Random.Shared.NextInt64(0, (long)cappedMilliseconds + 1);
    }
}
