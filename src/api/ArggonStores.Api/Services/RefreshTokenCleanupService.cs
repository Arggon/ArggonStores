using ArggonStores.Domain.Abstractions;

namespace ArggonStores.Api.Services;

public class RefreshTokenCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RefreshTokenCleanupService> _logger;

    public RefreshTokenCleanupService(IServiceScopeFactory scopeFactory, ILogger<RefreshTokenCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<IRefreshTokenRepository>();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

                var pruned = await repository.PruneExpiredAsync(stoppingToken);
                await unitOfWork.SaveChangesAsync(stoppingToken);

                _logger.LogInformation("Pruned {Count} expired/revoked refresh tokens", pruned);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to prune expired/revoked refresh tokens");
            }

            await Task.Delay(TimeSpan.FromDays(1), stoppingToken);
        }
    }
}
