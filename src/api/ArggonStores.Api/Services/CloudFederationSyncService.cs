using ArggonStores.Application.Common;
using ArggonStores.Application.Federation;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

public sealed class CloudFederationSyncService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeploymentModePolicy _deploymentModePolicy;
    private readonly IOptionsMonitor<CloudFederationOptions> _optionsMonitor;
    private readonly ILogger<CloudFederationSyncService> _logger;

    public CloudFederationSyncService(
        IServiceScopeFactory scopeFactory,
        IDeploymentModePolicy deploymentModePolicy,
        IOptionsMonitor<CloudFederationOptions> optionsMonitor,
        ILogger<CloudFederationSyncService> logger)
    {
        _scopeFactory = scopeFactory;
        _deploymentModePolicy = deploymentModePolicy;
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var initialOptions = _optionsMonitor.CurrentValue;
        var enabled = initialOptions.Enabled ?? (_deploymentModePolicy.Mode == DeploymentMode.SelfHosted);
        if (!enabled)
            return;

        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var options = _optionsMonitor.CurrentValue;
            var intervalMinutes = Math.Clamp(options.SyncIntervalMinutes, 1, 1440);

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var coordinator = scope.ServiceProvider.GetRequiredService<ICloudFederationSyncCoordinator>();
                await coordinator.SyncAllActiveStoresAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Periodic cloud federation sync iteration failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), stoppingToken);
        }
    }
}
