using ArggonStores.Application.Retention;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

public class ExpiredPasswordResetCleanupService : BackgroundService
{
    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromHours(1);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiredPasswordResetCleanupService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

    public ExpiredPasswordResetCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiredPasswordResetCleanupService> logger,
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
            await Task.Delay(_initialDelay, _timeProvider, stoppingToken);

            using var timer = new PeriodicTimer(_period, _timeProvider);

            do
            {
                await PruneExpiredPasswordResetsAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "Expired password reset cleanup service stopped");
        }
    }

    private async Task PruneExpiredPasswordResetsAsync(CancellationToken stoppingToken)
    {
        try
        {
            int batchSize;
            using (var optsScope = _scopeFactory.CreateScope())
            {
                var options = optsScope.ServiceProvider.GetRequiredService<IOptions<RetentionOptions>>().Value;
                if (!options.ExpiredPasswordResetCleanupEnabled)
                    return;
                batchSize = Math.Clamp(options.ExpiredPasswordResetCleanupBatchSize <= 0 ? 200 : options.ExpiredPasswordResetCleanupBatchSize, 1, 2000);
            }

            using var scope = _scopeFactory.CreateScope();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>()
                .RunAsPlatform("expired-password-reset-cleanup"))
            {
                var repository = scope.ServiceProvider.GetRequiredService<ICustomerRepository>();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

                var pruned = await repository.ClearExpiredPasswordResetTokensAsync(batchSize, stoppingToken);
                await unitOfWork.SaveChangesAsync(stoppingToken);

                _logger.LogInformation("Cleared {Count} expired password-reset tokens", pruned);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to clear expired password-reset tokens");
        }
    }
}

internal static class ExpiredPasswordResetCleanupDiagnostics
{
    internal static string DbContextGuidance => "Resolve PosDbContext only inside a scope created for the sweep.";
}
