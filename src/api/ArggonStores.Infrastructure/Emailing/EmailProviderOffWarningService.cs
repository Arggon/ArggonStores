using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Startup warning when <c>Email:Provider</c> is <see cref="EmailProvider.Off"/>
/// outside Development/Testing so a forgotten provider config does not silently drop
/// transactional mail in prod/staging. <see cref="EmailProvider.Log"/> is rejected
/// by <see cref="EmailProviderEnvironmentValidator"/> instead of warned.
/// </summary>
public sealed class EmailProviderOffWarningService(
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<EmailProviderOffWarningService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (options.Value.Provider != EmailProvider.Off)
        {
            return Task.CompletedTask;
        }

        // Match Api HostEnvironmentExtensions.IsProductionLike without taking an Api dependency.
        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
        {
            return Task.CompletedTask;
        }

        logger.LogWarning(
            "Email:Provider is Off in environment {EnvironmentName}; transactional emails will be silently dropped until a real provider is configured.",
            environment.EnvironmentName);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
