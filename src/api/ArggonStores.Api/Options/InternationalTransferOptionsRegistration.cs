using ArggonStores.Application.Privacy;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

public static class InternationalTransferOptionsRegistration
{
    public const string EnabledKey = InternationalTransferOptions.SectionName + ":" + nameof(InternationalTransferOptions.Enabled);

    public const string EnabledEnvVar = "Privacy__InternationalTransfer__Enabled";

    public const string InvalidEnabledMessage =
        EnabledKey + " (env " + EnabledEnvVar + ") must be 'true' or 'false'. "
        + "An empty or other value is not the same as absent and stops startup. "
        + "Remove the setting entirely to keep asking for the consent, or set it to 'false' when the instance keeps personal data in the country.";

    public static IServiceCollection AddInternationalTransferOptions(
        this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(InternationalTransferOptions.SectionName);
        services.AddOptions<InternationalTransferOptions>()
            .Configure(_ => EnsureEnabledIsBoolean(section))
            .Bind(section)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<InternationalTransferOptions>, InternationalTransferOptionsValidator>();
        return services;
    }

    public static void EnsureEnabledIsBoolean(IConfiguration privacySection)
    {
        var raw = privacySection[nameof(InternationalTransferOptions.Enabled)];
        if (raw is null || bool.TryParse(raw, out _))
            return;

        throw new OptionsValidationException(
            Microsoft.Extensions.Options.Options.DefaultName,
            typeof(InternationalTransferOptions),
            [InvalidEnabledMessage]);
    }
}

public sealed class InternationalTransferOptionsValidator : IValidateOptions<InternationalTransferOptions>
{
    public ValidateOptionsResult Validate(string? name, InternationalTransferOptions options)
    {
        if (!options.Enabled)
            return ValidateOptionsResult.Success;

        var failures = new List<string>();
        Check(failures, nameof(InternationalTransferOptions.Provider), options.Provider, DataTransferConsent.ProviderMaxLength);
        Check(failures, nameof(InternationalTransferOptions.Country), options.Country, DataTransferConsent.CountryMaxLength);
        Check(failures, nameof(InternationalTransferOptions.TextVersion), options.TextVersion, DataTransferConsent.TextVersionMaxLength);
        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }

    private static void Check(List<string> failures, string name, string value, int maxLength)
    {
        var key = InternationalTransferOptions.SectionName + ":" + name;
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            failures.Add($"{key} must not be empty while {InternationalTransferOptionsRegistration.EnabledKey} is true.");
        }
        else if (trimmed.Length > maxLength)
        {
            failures.Add($"{key} must be at most {maxLength} characters (got {trimmed.Length}).");
        }
        else if (InternationalTransferConsentText.ContainsPlaceholder(trimmed))
        {
            failures.Add($"{key} must not contain the placeholders of the consent text.");
        }
        else if (HasControlCharacters(trimmed))
        {
            failures.Add($"{key} must not contain control characters.");
        }
    }

    private static bool HasControlCharacters(string value)
    {
        foreach (var c in value)
        {
            if (char.IsControl(c))
                return true;
        }

        return false;
    }
}
