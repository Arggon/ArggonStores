using ArggonStores.Api.Extensions;
using ArggonStores.Application.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Fail-fast re-validation of <c>Cors:AllowedOrigins</c> at API startup (Security P3 on #1267).
/// The deploy validates <c>PUBLIC_ORIGIN</c> and the AppHost validates the extra origins, but
/// the API is the last line: in production-like environments
/// (<see cref="HostEnvironmentExtensions.IsProductionLike"/>) every entry must be an exact
/// browser origin <c>https://host[:port]</c> (no path, query, fragment, user info or trailing
/// slash). A malformed origin aborts startup with a clear message (ValidateOnStart) instead of
/// silently failing CORS, the MercadoPago OAuth start Origin/Referer gate and the preapproval
/// return-URL allowlist, which all read this array. Development/Testing are not checked.
/// </summary>
public sealed class CorsOriginOptionsValidator : IValidateOptions<CorsOriginOptions>
{
    private readonly IHostEnvironment _environment;

    public CorsOriginOptionsValidator(IHostEnvironment environment)
    {
        _environment = environment;
    }

    public ValidateOptionsResult Validate(string? name, CorsOriginOptions options)
    {
        if (!_environment.IsProductionLike())
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        var origins = options.AllowedOrigins ?? [];
        for (var i = 0; i < origins.Length; i++)
        {
            if (!IsExactHttpsOrigin(origins[i]))
            {
                failures.Add(
                    $"Cors:AllowedOrigins:{i} ('{origins[i]}') must be an exact https origin such as " +
                    "https://arggonstores.com (no path, query, fragment, user info or trailing slash). " +
                    "Check PUBLIC_ORIGIN in the deploy variable group.");
            }
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }

    /// <summary>True when <paramref name="value"/> is exactly <c>https://host[:port]</c>.</summary>
    public static bool IsExactHttpsOrigin(string? value) =>
        !string.IsNullOrEmpty(value)
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
        && uri.HostNameType is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6
        && string.Equals(uri.GetLeftPart(UriPartial.Authority), value, StringComparison.OrdinalIgnoreCase);
}

public static class CorsOriginOptionsExtensions
{
    /// <summary>Registers <see cref="CorsOriginOptionsValidator"/> with ValidateOnStart.</summary>
    public static IServiceCollection AddCorsOriginValidation(this IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<CorsOriginOptions>, CorsOriginOptionsValidator>();
        services.AddOptions<CorsOriginOptions>().ValidateOnStart();
        return services;
    }
}
