using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Api.Auth.PlatformAdmin;

public static class PlatformAdminAuthExtensions
{
    /// <summary>
    /// Registers PlatformAdmin options (F19 kill switch + F12 pins), the dedicated JwtBearer
    /// scheme, and the scheme-bound <c>PlatformAdmin</c> authorization policy (F18).
    /// Admin API is Bearer-only (F14) — no cookie / interactive OIDC session is registered.
    /// </summary>
    public static AuthenticationBuilder AddPlatformAdminAuth(
        this AuthenticationBuilder authentication,
        IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        services.AddSingleton<IValidateOptions<PlatformAdminOptions>, PlatformAdminOptionsValidator>();
        services.AddOptions<PlatformAdminOptions>()
            .Bind(configuration.GetSection(PlatformAdminAuthDefaults.ConfigSection))
            .ValidateOnStart();

        services.AddSingleton<IAuthorizationHandler, PlatformAdminAuthorizationHandler>();

        authentication.AddJwtBearer(PlatformAdminAuthDefaults.AuthenticationScheme, options =>
        {
            // Resolved at request time via IOptions monitor inside events; capture config snapshot for handler setup.
            var snapshot = configuration.GetSection(PlatformAdminAuthDefaults.ConfigSection).Get<PlatformAdminOptions>()
                           ?? new PlatformAdminOptions();

            if (environment.IsEnvironment("Testing"))
            {
                // Testing: accept unsigned JWTs (same pattern as staff) but still pin iss/aud/tid in OnTokenValidated (A9).
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = false,
                    ValidateIssuerSigningKey = false,
                    SignatureValidator = (token, _) => new JsonWebToken(token),
                };
            }
            else
            {
                var authority = snapshot.ResolveAuthority();
                options.Authority = string.IsNullOrWhiteSpace(authority) ? null : authority;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = string.IsNullOrWhiteSpace(authority) ? null : authority,
                    ValidateAudience = true,
                    ValidAudience = string.IsNullOrWhiteSpace(snapshot.Audience) ? null : snapshot.Audience.Trim(),
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    // When kill switch is off and Entra is not configured, keep the scheme registered
                    // but with no signing keys so any token fails closed.
                    IssuerSigningKeys = string.IsNullOrWhiteSpace(authority)
                        ? Array.Empty<SecurityKey>()
                        : null,
                };

                // Require HTTPS metadata outside Development.
                options.RequireHttpsMetadata = !environment.IsDevelopment();
            }

            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = PlatformAdminTokenValidation.OnTokenValidated,
                OnMessageReceived = context =>
                {
                    // F14 — Bearer-only: ignore access_token query (hubs use staff scheme).
                    return Task.CompletedTask;
                },
            };
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(PlatformAdminAuthDefaults.PolicyName, policy =>
            {
                policy.AddAuthenticationSchemes(PlatformAdminAuthDefaults.AuthenticationScheme);
                policy.RequireAuthenticatedUser();
                policy.Requirements.Add(new PlatformAdminRequirement());
            });
        });

        return authentication;
    }

    /// <summary>
    /// F19 — when the kill switch is off, every admin route returns 404 (surface hidden).
    /// A3 — when an admin token authenticates on a non-admin route, return 403.
    /// </summary>
    public static IApplicationBuilder UsePlatformAdminGate(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var options = context.RequestServices.GetRequiredService<IOptions<PlatformAdminOptions>>().Value;
            var path = context.Request.Path;
            var isAdminRoute = path.StartsWithSegments(
                PlatformAdminAuthDefaults.RoutePrefix,
                StringComparison.OrdinalIgnoreCase);

            if (isAdminRoute && !options.Enabled)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            if (options.Enabled && !isAdminRoute)
            {
                var result = await context.AuthenticateAsync(PlatformAdminAuthDefaults.AuthenticationScheme);
                if (result.Succeeded)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }

            await next();
        });
    }
}
