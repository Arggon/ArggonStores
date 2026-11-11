using ArggonStores.Application.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

public static class EmailServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="EmailOptions"/> and registers <see cref="IEmailSender"/>.
    /// Default provider is Off (no-op). Log / Smtp are selected when configured.
    /// </summary>
    public static IServiceCollection AddEmailSender(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailProviderEnvironmentValidator>();
        services.AddSingleton<IValidateOptions<EmailOptions>, ConstanciaEmailDeliveryProviderValidator>();
        services.AddOptions<EmailOptions>().ValidateOnStart();

        services.AddSingleton<ISmtpClientFactory, SystemNetSmtpClientFactory>();
        services.AddHostedService<EmailProviderOffWarningService>();

        services.AddSingleton<IEmailSender>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<EmailOptions>>().Value;
            return options.Provider switch
            {
                EmailProvider.Smtp => ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp),
                EmailProvider.Log => ActivatorUtilities.CreateInstance<LoggingEmailSender>(sp),
                EmailProvider.Acs => CreateAcsSender(sp),
                _ => ActivatorUtilities.CreateInstance<NoOpEmailSender>(sp),
            };
        });

        // Probe: reuse Acs sender when Provider=Acs; otherwise a no-op that fails closed.
        services.AddSingleton<IEmailOperationStatusProbe>(sp =>
        {
            var sender = sp.GetRequiredService<IEmailSender>();
            if (sender is IEmailOperationStatusProbe probe)
                return probe;
            return new NoOpEmailOperationStatusProbe();
        });

        return services;
    }

    private static AcsEmailSender CreateAcsSender(IServiceProvider sp)
    {
        var transport = ActivatorUtilities.CreateInstance<AzureAcsEmailTransport>(sp);
        return ActivatorUtilities.CreateInstance<AcsEmailSender>(sp, transport);
    }
}

/// <summary>Fails host startup when Email options are inconsistent with the selected provider.</summary>
public sealed class EmailOptionsValidator : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        var failures = options.Validate();
        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class NoOpEmailOperationStatusProbe : IEmailOperationStatusProbe
{
    public Task<EmailSendResult> ProbeAsync(string operationId, CancellationToken cancellationToken = default) =>
        Task.FromResult(EmailSendResult.Fail("email-provider-does-not-support-probe"));
}
