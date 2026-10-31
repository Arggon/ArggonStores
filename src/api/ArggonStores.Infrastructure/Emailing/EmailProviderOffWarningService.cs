using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Startup warning when <c>Email:Provider</c> is <see cref="EmailProvider.Off"/> or
/// <see cref="EmailProvider.Log"/> outside Development/Testing so a forgotten sink
/// does not silently drop (or only log) transactional mail in prod/staging.
/// </summary>
public sealed class EmailProviderOffWarningService(
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<EmailProviderOffWarningService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var provider = options.Value.Provider;
        if (provider is not (EmailProvider.Off or EmailProvider.Log))
        {
            return Task.CompletedTask;
        }

        // Match Api HostEnvironmentExtensions.IsProductionLike without taking an Api dependency.
        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
        {
            return Task.CompletedTask;
        }

        if (provider == EmailProvider.Log)
        {
            logger.LogWarning(
                "Email:Provider is Log in environment {EnvironmentName}; transactional emails are logged only and never delivered. Use Smtp (e.g. SendGrid) for real delivery.",
                environment.EnvironmentName);
        }
        else
        {
            logger.LogWarning(
                "Email:Provider is Off in environment {EnvironmentName}; transactional emails will be silently dropped until a real provider is configured.",
                environment.EnvironmentName);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
