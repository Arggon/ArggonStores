using ArggonStores.Api.Extensions;
using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Fail-fast validation for <see cref="PosSettings"/> at options binding.
///
/// Currency rules (task-issue-75): <see cref="PosSettings.CurrencySymbol"/> and
/// <see cref="PosSettings.CurrencyCode"/> are emitted verbatim in the public payload
/// GET /api/public/stores/{subdomain} and rendered on every storefront price, so an
/// unbounded or control-character-laden value would propagate to the whole client
/// render. Rules:
/// - not empty after trim;
/// - bounded length (8 chars for the symbol, 3 for the ISO code);
/// - no control characters.
/// The currency code must additionally be a 3-letter ISO 4217 alphabetic code.
///
/// MercadoPago rollback (#981 / #978): in production-like environments
/// (<see cref="HostEnvironmentExtensions.IsProductionLike"/> — anything that is not
/// Development or Testing, including Staging),
/// <c>PosSettings:MercadoPago:FallbackEnabled</c> must be false. When true, payment
/// runtime can charge with the platform/global access token (design D6), which would
/// custody shopper funds outside the merchant account.
///
/// ValidateOnStart is enabled in <see cref="PosSettingsOptionsExtensions"/>, so a
/// bad value aborts startup with a clear message instead of surfacing silently
/// downstream. Defaults on <see cref="PosSettings"/> ("$" / "ARS", FallbackEnabled
/// false) pass validation, so environments that do not configure PosSettings
/// (Testing, integration-test factories) keep working unchanged.
/// </summary>
public sealed class PosSettingsValidator : IValidateOptions<PosSettings>
{
    public const int MaxCurrencySymbolLength = 8;
    public const int CurrencyCodeLength = 3;

    private readonly IHostEnvironment _environment;

    public PosSettingsValidator(IHostEnvironment environment)
    {
        _environment = environment;
    }

    public ValidateOptionsResult Validate(string? name, PosSettings options)
    {
        var failures = new List<string>();

        ValidateCurrencyValue(
            options.CurrencySymbol,
            displayName: nameof(PosSettings.CurrencySymbol),
            exactLength: null,
            maxLength: MaxCurrencySymbolLength,
            predicate: null,
            predicateDescription: null,
            failures);

        ValidateCurrencyValue(
            options.CurrencyCode,
            displayName: nameof(PosSettings.CurrencyCode),
            exactLength: CurrencyCodeLength,
            maxLength: CurrencyCodeLength,
            predicate: char.IsAsciiLetter,
            predicateDescription: "3-letter ISO 4217 alphabetic code",
            failures);

        // CS0618: MercadoPago global block is obsolete (per-store OAuth) but kept for
        // the D6 rollback switch — this check exists so production-like hosts can never
        // flip it on (same gate as Program.cs MercadoPago credential fail-fast).
#pragma warning disable CS0618
        if (_environment.IsProductionLike() && options.MercadoPago.FallbackEnabled)
#pragma warning restore CS0618
        {
            failures.Add(
                "PosSettings:MercadoPago:FallbackEnabled must be false outside Development/Testing " +
                "(Production, Staging, and other production-like environments). " +
                "When true, shopper charges can use the platform MercadoPago access token " +
                "instead of the merchant's OAuth credentials (custody risk; see #981 / #978).");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }

    private static void ValidateCurrencyValue(
        string? value,
        string displayName,
        int? exactLength,
        int maxLength,
        Func<char, bool>? predicate,
        string? predicateDescription,
        List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"PosSettings:{displayName} must not be empty.");
            return;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            failures.Add(
                exactLength is null
                    ? $"PosSettings:{displayName} must be at most {maxLength} characters (got {trimmed.Length})."
                    : $"PosSettings:{displayName} must be exactly {exactLength} characters (got {trimmed.Length}).");
        }
        else if (exactLength is not null && trimmed.Length != exactLength)
        {
            failures.Add($"PosSettings:{displayName} must be exactly {exactLength} characters (got {trimmed.Length}).");
        }

        foreach (var c in trimmed)
        {
            if (char.IsControl(c))
            {
                failures.Add($"PosSettings:{displayName} must not contain control characters.");
                break;
            }
        }

        if (predicate is not null && trimmed.Length == exactLength && !trimmed.All(predicate))
        {
            failures.Add($"PosSettings:{displayName} must be a {predicateDescription} (got '{trimmed}').");
        }
    }
}

public static class PosSettingsOptionsExtensions
{
    /// <summary>
    /// Registers <see cref="PosSettingsValidator"/> and turns on
    /// <see cref="OptionsBuilderExtensions.ValidateOnStart{TOptions}(Microsoft.Extensions.Options.OptionsBuilder{TOptions})"/>
    /// so invalid currency or production-like MercadoPago fallback configuration fails at host startup.
    /// </summary>
    public static IServiceCollection AddPosSettingsValidation(this IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<PosSettings>, PosSettingsValidator>();
        services.AddOptions<PosSettings>().ValidateOnStart();
        return services;
    }
}
