public sealed class StaleCartCleanupService(IServiceScopeFactory scopeFactory, ILogger<StaleCartCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), TimeProvider.System);
        while (await timer.WaitForNextTickAsync(stoppingToken)) { await CleanupAsync(stoppingToken); }
    }
    private async Task CleanupAsync(CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        using (scope.ServiceProvider.GetRequiredService<ITenantContext>().RunAsPlatform("stale-cart-cleanup")) { logger.LogInformation("cleanup"); }
    }
}
