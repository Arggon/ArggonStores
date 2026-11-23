using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;
















public static class MerchantAgreementOptionsRegistration
{
    public const string PublishedKey = MerchantAgreementOptions.PublishedConfigKey;

    public const string PublishedEnvVar =
        MerchantAgreementOptions.SectionName + "__" + nameof(MerchantAgreementOptions.Published);

    public const string InvalidPublishedMessage =
        PublishedKey + " (env " + PublishedEnvVar + ") must be 'true' or 'false'. "
        + "An empty or other value is not the same as absent and stops startup. "
        + "Remove the setting entirely (or set it to 'false') to keep signup and acceptance closed.";

    public static IServiceCollection AddMerchantAgreementOptions(
        this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(MerchantAgreementOptions.SectionName);
        services.AddOptions<MerchantAgreementOptions>()


            .Configure(_ => EnsurePublishedIsBoolean(section))
            .Bind(section)
            .ValidateOnStart();


        services.AddHostedService(sp => new LegacySelfSignupKeyWarning(
            section, sp.GetRequiredService<ILogger<LegacySelfSignupKeyWarning>>()));
        return services;
    }





    public static void EnsurePublishedIsBoolean(IConfiguration merchantAgreementSection)
    {
        var raw = merchantAgreementSection[nameof(MerchantAgreementOptions.Published)];
        if (raw is null || bool.TryParse(raw, out _))
            return;

        throw new OptionsValidationException(
            Microsoft.Extensions.Options.Options.DefaultName,
            typeof(MerchantAgreementOptions),
            [InvalidPublishedMessage]);
    }
}







public sealed class LegacySelfSignupKeyWarning : IHostedService
{
    public const string LegacyKey = MerchantAgreementOptions.SectionName + ":SelfSignupEnabled";
    public const string LegacyEnvVar = MerchantAgreementOptions.SectionName + "__SelfSignupEnabled";

    private readonly IConfiguration _merchantAgreementSection;
    private readonly ILogger<LegacySelfSignupKeyWarning> _logger;

    public LegacySelfSignupKeyWarning(IConfiguration merchantAgreementSection, ILogger<LegacySelfSignupKeyWarning> logger)
    {
        _merchantAgreementSection = merchantAgreementSection;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        WarnIfPresent();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;


    public bool WarnIfPresent()
    {
        if (_merchantAgreementSection["SelfSignupEnabled"] is null)
            return false;

        _logger.LogWarning(
            "{LegacyKey} (env {LegacyEnvVar}) is set but is no longer read: it opens and closes nothing. "
            + "The release gate is {PublishedKey} (env {PublishedEnvVar}). Remove the old setting.",
            LegacyKey,
            LegacyEnvVar,
            MerchantAgreementOptionsRegistration.PublishedKey,
            MerchantAgreementOptionsRegistration.PublishedEnvVar);
        return true;
    }
}
