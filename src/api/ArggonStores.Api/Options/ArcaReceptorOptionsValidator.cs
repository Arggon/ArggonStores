using System.Net;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Validates <c>Billing:Receptor:Arca</c> with fail-fast startup semantics: a value that is
/// present but malformed stops the host instead of silently changing behavior (in particular a
/// typo in <c>Environment</c> must never fall back to a default). Missing optional wiring is
/// valid: with no certificate source the adapter stays inert and the seed source remains
/// registered (fail-closed). Error messages name the key only and never echo a secret value.
/// </summary>
public sealed class ArcaReceptorOptionsValidator : IValidateOptions<ArcaReceptorOptions>
{
    public ValidateOptionsResult Validate(string? name, ArcaReceptorOptions options)
    {
        var failures = new List<string>();
        var section = ArcaReceptorOptions.SectionName;

        var environment = options.Environment?.Trim();
        if (!string.Equals(environment, ArcaReceptorOptions.Homologacion, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(environment, ArcaReceptorOptions.Production, StringComparison.OrdinalIgnoreCase))
        {
            failures.Add(
                $"{section}:Environment must be '{ArcaReceptorOptions.Homologacion}' or '{ArcaReceptorOptions.Production}'.");
        }

        if (string.IsNullOrWhiteSpace(options.ServiceName)
            || !options.ServiceName.Trim().All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            failures.Add($"{section}:ServiceName must be a lowercase ARCA service name (for example 'wsfe').");
        }

        if (!string.IsNullOrWhiteSpace(options.Cuit)
            && ArcaReceptorOptions.NormalizeCuit(options.Cuit).Length != 11)
        {
            failures.Add($"{section}:Cuit must have 11 digits when provided.");
        }

        ValidateEndpoint(options.LoginEndpoint, $"{section}:LoginEndpoint", failures);
        ValidateEndpoint(options.FeParamEndpoint, $"{section}:FeParamEndpoint", failures);

        if (!string.IsNullOrWhiteSpace(options.CertificatePkcs12Base64)
            && !IsBase64(options.CertificatePkcs12Base64))
        {
            failures.Add($"{section}:CertificatePkcs12Base64 must be valid base64.");
        }

        if (!string.IsNullOrWhiteSpace(options.PrivateKeyPath)
            && string.IsNullOrWhiteSpace(options.CertificatePath))
        {
            failures.Add($"{section}:PrivateKeyPath requires CertificatePath (PEM certificate).");
        }

        CheckRange(options.TicketRefreshMarginMinutes, 0, 120, $"{section}:TicketRefreshMarginMinutes", failures);
        CheckRange(options.TicketMaxLifetimeMinutes, 1, 720, $"{section}:TicketMaxLifetimeMinutes", failures);
        CheckRange(options.CacheTtlSeconds, 1, 86_400, $"{section}:CacheTtlSeconds", failures);
        CheckRange(options.StaleRetentionSeconds, 0, 2_592_000, $"{section}:StaleRetentionSeconds", failures);
        CheckRange(options.HttpTimeoutSeconds, 1, 300, $"{section}:HttpTimeoutSeconds", failures);
        CheckRange(options.FailureBackoffSeconds, 0, 600, $"{section}:FailureBackoffSeconds", failures);

        var digest = options.TicketSigningDigest?.Trim().ToUpperInvariant().Replace("-", string.Empty, StringComparison.Ordinal);
        if (digest is not ("SHA256" or "SHA1"))
            failures.Add($"{section}:TicketSigningDigest must be SHA256 or SHA1.");

        ValidateConditionMap(options, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidateConditionMap(ArcaReceptorOptions options, List<string> failures)
    {
        var section = ArcaReceptorOptions.SectionName;
        var seenIds = new HashSet<int>();
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in options.ConditionMap)
        {
            if (entry.ArcaId <= 0)
                failures.Add($"{section}:ConditionMap entries need a positive official ARCA CondicionIVAReceptorId.");
            else if (!seenIds.Add(entry.ArcaId))
                failures.Add($"{section}:ConditionMap repeats the ARCA ID {entry.ArcaId}.");

            if (!ReceptorDocRules.IsKnownKey(entry.Key))
                failures.Add($"{section}:ConditionMap maps ARCA ID {entry.ArcaId} to an unknown receptor key.");
            else if (!seenKeys.Add(entry.Key))
                failures.Add($"{section}:ConditionMap maps more than one ARCA ID to receptor key '{entry.Key}'.");
        }
    }

    private static void ValidateEndpoint(string? value, string key, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            failures.Add($"{key} must be an absolute https URL.");
        }
    }

    private static void CheckRange(int value, int min, int max, string key, List<string> failures)
    {
        if (value < min || value > max)
            failures.Add($"{key} must be between {min} and {max}.");
    }

    private static bool IsBase64(string value)
    {
        try
        {
            Convert.FromBase64String(value.Trim());
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>
/// Conditional DI for the receptor condition source (task-1266-condition-seed-or-feparam, Q1
/// option (b)). The live ARCA adapter is registered <b>only</b> when
/// <c>Billing:Receptor:Arca:Enabled</c> is true and a CUIT plus certificate source are configured;
/// otherwise <see cref="ConfigSeedReceptorConditionSource"/> stays registered — the empty-seed,
/// fail-closed behavior is unchanged. No default in code or appsettings enables anything.
/// </summary>
public static class ArcaReceptorRegistration
{
    public static IServiceCollection AddReceptorConditionSource(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var section = configuration.GetSection(ArcaReceptorOptions.SectionName);
        services.AddOptions<ArcaReceptorOptions>()
            .Bind(section)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ArcaReceptorOptions>, ArcaReceptorOptionsValidator>();

        var arca = section.Get<ArcaReceptorOptions>() ?? new ArcaReceptorOptions();
        if (!arca.IsConfigured)
        {
            services.AddSingleton<IReceptorConditionSource, ConfigSeedReceptorConditionSource>();
            return services;
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new ArcaSoapHttpClient(
            new HttpClient(new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                AutomaticDecompression = DecompressionMethods.None,
            })
            {
                Timeout = TimeSpan.FromSeconds(Math.Clamp(arca.HttpTimeoutSeconds, 1, 300)),
            }));
        services.AddSingleton<ArcaCertificateProvider>();
        services.AddSingleton<ArcaCmsSigner>();
        services.AddSingleton<ArcaWsaaClient>();
        services.AddSingleton<IArcaTicketProvider, ArcaTicketProvider>();
        services.AddSingleton<IArcaFeParamClient, ArcaFeParamClient>();
        services.AddSingleton<ArcaReceptorConditionSource>();
        services.AddSingleton<IReceptorConditionSource>(sp => sp.GetRequiredService<ArcaReceptorConditionSource>());
        return services;
    }

    /// <summary>
    /// True when the switch is on but the instance is not fully configured (CUIT/certificate not
    /// wired yet). Program logs one warning and the seed source keeps the app fail-closed.
    /// </summary>
    public static bool IsEnabledButUnconfigured(IConfiguration configuration)
    {
        var arca = configuration.GetSection(ArcaReceptorOptions.SectionName).Get<ArcaReceptorOptions>()
            ?? new ArcaReceptorOptions();
        return arca.Enabled && !arca.IsConfigured;
    }
}
