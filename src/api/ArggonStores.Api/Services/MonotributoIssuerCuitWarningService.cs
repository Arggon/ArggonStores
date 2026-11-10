using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Services;

/// <summary>
/// Logs <see cref="BillingOptionsValidator.IssuerCuitNotConfiguredWarning"/> once at
/// startup when the tripwire is on and the issuer CUIT is missing or not 11 digits.
/// Does not fail the host. The message is a constant and contains no CUIT value.
/// </summary>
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
