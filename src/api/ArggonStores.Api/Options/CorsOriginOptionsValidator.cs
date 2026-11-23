using ArggonStores.Api.Extensions;
using ArggonStores.Application.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;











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

    public static IServiceCollection AddCorsOriginValidation(this IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<CorsOriginOptions>, CorsOriginOptionsValidator>();
        services.AddOptions<CorsOriginOptions>().ValidateOnStart();
        return services;
    }
}
