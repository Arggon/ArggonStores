using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Binds <see cref="MerchantAgreementOptions"/> with fail-fast startup validation of the
/// <c>MerchantAgreement:Published</c> release gate (#1299, Security P2-1; renamed from
/// <c>MerchantAgreement:SelfSignupEnabled</c>, which is no longer read, in the #1299 follow-up).
///
/// A non-boolean value (empty, <c>1</c>, <c>yes</c>, garbage) can't bind to a <see cref="bool"/>.
/// Bound lazily, it threw on every <see cref="IOptions{TOptions}.Value"/> read, so every store,
/// public-store and storefront request returned 500 while <c>/health</c> stayed green. Here the
/// raw value is checked before binding and the options are resolved on start, so a bad value
/// stops the host and the revision never takes traffic.
///
/// Absent means closed (<c>false</c>). An empty value is <b>not</b> absent: it fails startup.
/// Only <c>true</c> or <c>false</c> (any case, surrounding whitespace ignored) are accepted.
/// The error names the key and never echoes the configured value or any other config.
/// </summary>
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
            // Registered before Bind, so it runs first and replaces the binder's
            // "Failed to convert configuration value '…'" error (which echoes the value).
            .Configure(_ => EnsurePublishedIsBoolean(section))
            .Bind(section)
            .ValidateOnStart();
        // Architect (#1305 review): the legacy key is inert; say so at startup instead of letting
        // whoever set it believe it opens or closes anything.
        services.AddHostedService(sp => new LegacySelfSignupKeyWarning(
            section, sp.GetRequiredService<ILogger<LegacySelfSignupKeyWarning>>()));
        return services;
    }

    /// <summary>
    /// Throws <see cref="OptionsValidationException"/> when the key is present but is not
    /// <c>true</c>/<c>false</c>. A missing key (null) passes and binds to the <c>false</c> default.
    /// </summary>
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

/// <summary>
/// Logs one startup Warning when the legacy <c>MerchantAgreement:SelfSignupEnabled</c> key (#1299,
/// renamed to <c>MerchantAgreement:Published</c> in the follow-up) is present in live config, for
/// example as a Container App env var. The key is no longer read, so it opens and closes nothing.
/// The message names the keys only and never the configured value.
/// </summary>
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

    /// <summary>Returns true when the legacy key is present (even empty) and the Warning was logged.</summary>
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
