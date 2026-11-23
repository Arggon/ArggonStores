using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;






public sealed class MonotributoIssuerCuitWarningService(
    IOptions<BillingOptions> options,
    ILogger<MonotributoIssuerCuitWarningService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var warning = BillingOptionsValidator.GetMonotributoIssuerCuitWarning(options.Value);
        if (warning is not null)
            logger.LogWarning(BillingOptionsValidator.IssuerCuitNotConfiguredWarning);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
