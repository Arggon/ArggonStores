public sealed class StaleCartCleanupService(ICartRepository carts) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true) { await carts.PruneAsync(); await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
    }
}
