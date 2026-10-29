using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.Services;

public class RefreshTokenCleanupService : BackgroundService
{
    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromHours(1);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RefreshTokenCleanupService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public RefreshTokenCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<RefreshTokenCleanupService> logger,
        TimeSpan? initialDelay = null,
        TimeSpan? period = null,
        TimeProvider? timeProvider = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _initialDelay = initialDelay ?? DefaultInitialDelay;
        _period = period ?? DefaultPeriod;
        // The clock drives both the initial delay and the periodic schedule.
        // TimeProvider.System (identical production behavior) by default; the DI
        // registration resolves the app's registered clock, so tests can drive
        // the schedule deterministically with a FakeTimeProvider
        // (task-remaining-timing-apitests: injectable time instead of
        // wall-clock waits).
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(_initialDelay, _timeProvider, stoppingToken);

            using var timer = new PeriodicTimer(_period, _timeProvider);

            do
            {
                await PruneExpiredTokensAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "Refresh token cleanup service stopped");
        }
    }

    private async Task PruneExpiredTokensAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>()
                .RunAsPlatform("refresh-token-cleanup"))
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRefreshTokenRepository>();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

                var pruned = await repository.PruneExpiredAsync(stoppingToken);
                await unitOfWork.SaveChangesAsync(stoppingToken);

                _logger.LogInformation("Pruned {Count} expired/revoked refresh tokens", pruned);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to prune expired/revoked refresh tokens");
        }
    }
}
