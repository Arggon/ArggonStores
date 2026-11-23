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


                tvp.IssuerSigningKeys = string.IsNullOrWhiteSpace(authority)
                    ? Array.Empty<SecurityKey>()
                    : null;
                options.TokenValidationParameters = tvp;
                options.RequireHttpsMetadata = !environment.IsDevelopment();
            }


            options.MapInboundClaims = false;

            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = PlatformAdminTokenValidation.OnTokenValidated,
                OnMessageReceived = context =>
                {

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


            options.AddPolicy(PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName, policy =>
            {
                policy.AddAuthenticationSchemes(PlatformAdminAuthDefaults.AuthenticationScheme);
                policy.RequireAuthenticatedUser();
                policy.Requirements.Add(new RequireRecentStepUpRequirement());
            });
        });

        return authentication;
    }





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


    public static IApplicationBuilder UsePlatformAdminAuthLockout(this IApplicationBuilder app) =>
        app.UseMiddleware<PlatformAdminAuthLockoutMiddleware>();





    public static IApplicationBuilder UsePlatformAdminWriteRateLimit(this IApplicationBuilder app) =>
        app.UseMiddleware<PlatformAdminWriteRateLimitMiddleware>();
}
