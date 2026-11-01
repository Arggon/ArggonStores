using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Api.Auth.PlatformAdmin;

public static class PlatformAdminAuthExtensions
{
    /// <summary>
    /// Registers PlatformAdmin options (F19 kill switch + F12 pins), the dedicated JwtBearer
    /// scheme, the scheme-bound <c>PlatformAdmin</c> policy (F18), and <c>RequireRecentStepUp</c> (F5/S3).
    /// Admin API is Bearer-only (F14) — no cookie / interactive OIDC session is registered.
    /// Lifetime: ClockSkew ~30s; max (exp − iat) and age ≤ 15m (F6 / F13 / Security P2).
    /// F13 — no long-lived admin refresh is registered or requested (access-token-only).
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
        services.AddSingleton<IAuthorizationHandler, RequireRecentStepUpAuthorizationHandler>();
        services.AddSingleton<PlatformAdminAuthFailureTracker>();
        services.AddSingleton<PlatformAdminWriteRateLimiter>();
        services.AddSingleton<IPlatformAdminWriteRateLimiter>(sp => sp.GetRequiredService<PlatformAdminWriteRateLimiter>());

        authentication.AddJwtBearer(PlatformAdminAuthDefaults.AuthenticationScheme, options =>
        {
            var snapshot = configuration.GetSection(PlatformAdminAuthDefaults.ConfigSection).Get<PlatformAdminOptions>()
                           ?? new PlatformAdminOptions();
            var authority = snapshot.ResolveAuthority();
            var audience = string.IsNullOrWhiteSpace(snapshot.Audience) ? null : snapshot.Audience.Trim();

            // Shared F6 lifetime pins for Testing and non-Testing (Security P2 — never disable lifetime).
            TokenValidationParameters BuildBase() => new()
            {
                ValidateIssuer = true,
                ValidIssuer = string.IsNullOrWhiteSpace(authority) ? null : authority,
                ValidateAudience = true,
                ValidAudience = audience,
                ValidateLifetime = true,
                ClockSkew = PlatformAdminOptions.AccessTokenClockSkew,
                LifetimeValidator = PlatformAdminTokenValidation.ValidateLifetime,
                ValidateIssuerSigningKey = true,
            };

            if (environment.IsEnvironment("Testing"))
            {
                // Real signature + lifetime validation with a dedicated test HMAC key
                // (not SignatureValidator / ValidateLifetime=false — Security P2).
                var tvp = BuildBase();
                tvp.IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(PlatformAdminAuthDefaults.TestingHmacKey));
                options.TokenValidationParameters = tvp;
                options.RequireHttpsMetadata = false;
            }
            else
            {
                var tvp = BuildBase();
                options.Authority = string.IsNullOrWhiteSpace(authority) ? null : authority;
                // When kill switch is off and Entra is not configured, keep the scheme registered
                // but with no signing keys so any token fails closed.
                tvp.IssuerSigningKeys = string.IsNullOrWhiteSpace(authority)
                    ? Array.Empty<SecurityKey>()
                    : null;
                options.TokenValidationParameters = tvp;
                options.RequireHttpsMetadata = !environment.IsDevelopment();
            }

            // Keep JWT claim types as issued (oid/amr/acrs) — do not map to long WS-* URIs.
            options.MapInboundClaims = false;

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

            // F5 / S3 — recent auth_time + MFA amr and/or matching ACR. Scheme-bound like PlatformAdmin.
            options.AddPolicy(PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName, policy =>
            {
                policy.AddAuthenticationSchemes(PlatformAdminAuthDefaults.AuthenticationScheme);
                policy.RequireAuthenticatedUser();
                policy.Requirements.Add(new RequireRecentStepUpRequirement());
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
            var options = context.RequestServices.GetRequiredService<IOptionsMonitor<PlatformAdminOptions>>().CurrentValue;
            var path = context.Request.Path;
            var isAdminRoute = path.StartsWithSegments(
                PlatformAdminAuthDefaults.RoutePrefix,
                StringComparison.OrdinalIgnoreCase);

            if (isAdminRoute && !options.Enabled)
            {
                var logger = context.RequestServices.GetService<ILoggerFactory>()
                    ?.CreateLogger("ArggonStores.Api.Auth.PlatformAdmin");
                logger?.LogInformation(
                    "PlatformAdmin surface blocked by kill switch (path={Path}, reason=disabled).",
                    path.Value);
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

    /// <summary>#1093 S4 / F15 — count admin-route 401s and lock out the IP after the configured threshold.</summary>
    public static IApplicationBuilder UsePlatformAdminAuthLockout(this IApplicationBuilder app) =>
        app.UseMiddleware<PlatformAdminAuthLockoutMiddleware>();

    /// <summary>
    /// #1093 S4 / F15 — post-auth write budget keyed on validated oid (Security P2-2).
    /// Register after <c>UseAuthorization</c>.
    /// </summary>
    public static IApplicationBuilder UsePlatformAdminWriteRateLimit(this IApplicationBuilder app) =>
        app.UseMiddleware<PlatformAdminWriteRateLimitMiddleware>();
}
