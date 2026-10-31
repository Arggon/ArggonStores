using System.IdentityModel.Tokens.Jwt;
using JwtClaims = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// F12 / A9 / F6 — pin tid/iss/aud, reject staff azp, reject StoreId, reject groups overage,
/// and enforce ≤15m access-token max age on every PlatformAdmin token.
/// </summary>
public static class PlatformAdminTokenValidation
{
    /// <summary>
    /// F6 — ClockSkew ~30s; require <c>iat</c> (no nbf fallback); reject future <c>iat</c>/<c>nbf</c>,
    /// <c>nbf &gt; iat</c>, (exp − iat)/(exp − nbf) &gt; 15m, or (utcNow − iat) &gt; 15m (plus skew).
    /// Used on both Testing (HMAC) and non-Testing (Entra) paths.
    /// </summary>
    public static bool ValidateLifetime(
        DateTime? notBefore,
        DateTime? expires,
        SecurityToken securityToken,
        TokenValidationParameters validationParameters)
    {
        if (!expires.HasValue)
            return false;

        var skew = validationParameters.ClockSkew;
        var now = DateTime.UtcNow;
        var expiresUtc = expires.Value.ToUniversalTime();

        if (expiresUtc + skew < now)
            return false;

        if (notBefore.HasValue && notBefore.Value.ToUniversalTime() - skew > now)
            return false;

        // Security P2 — missing iat fails closed (never fall back to nbf).
        var issued = TryReadIssuedAt(securityToken);
        if (!issued.HasValue)
            return false;

        var issuedUtc = issued.Value.ToUniversalTime();

        // Future iat stretches the validity window — reject beyond ClockSkew.
        if (issuedUtc - skew > now)
            return false;

        // nbf after iat is an inconsistent lifetime shape.
        if (notBefore.HasValue && notBefore.Value.ToUniversalTime() > issuedUtc)
            return false;

        var max = PlatformAdminOptions.MaxAccessTokenLifetime;

        if (now - issuedUtc > max + skew)
            return false;

        if (expiresUtc - issuedUtc > max + skew)
            return false;

        // Also cap (exp − nbf) so an ancient nbf cannot open a long window beside a fresh iat.
        if (notBefore.HasValue && expiresUtc - notBefore.Value.ToUniversalTime() > max + skew)
            return false;

        return true;
    }

    public static Task OnTokenValidated(TokenValidatedContext context)
    {
        var options = context.HttpContext.RequestServices
            .GetRequiredService<IOptionsMonitor<PlatformAdminOptions>>().CurrentValue;
        var logger = context.HttpContext.RequestServices
            .GetService<ILoggerFactory>()
            ?.CreateLogger("ArggonStores.Api.Auth.PlatformAdmin");

        var principal = context.Principal;
        if (principal is null)
        {
            context.Fail("PlatformAdmin token has no principal.");
            return Task.CompletedTask;
        }

        var tid = principal.FindFirst(PlatformAdminAuthDefaults.TenantIdClaimType)?.Value
                  ?? principal.FindFirst("http://schemas.microsoft.com/identity/claims/tenantid")?.Value;
        if (string.IsNullOrWhiteSpace(tid) ||
            !string.Equals(tid, options.TenantId?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            context.Fail("PlatformAdmin token tid does not match PlatformAdmin:TenantId (F12/A9).");
            return Task.CompletedTask;
        }

        var issuer = principal.FindFirst("iss")?.Value
                     ?? principal.FindFirst(JwtClaims.Iss)?.Value;
        var expectedIssuer = options.ResolveIssuer();
        if (string.IsNullOrWhiteSpace(issuer) ||
            !string.Equals(issuer.TrimEnd('/'), expectedIssuer.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            context.Fail("PlatformAdmin token iss does not match the configured single-tenant issuer (F12/A9).");
            return Task.CompletedTask;
        }

        if (!string.IsNullOrWhiteSpace(issuer) && PlatformAdminOptionsValidator.IsMultiTenantAuthority(issuer))
        {
            context.Fail("PlatformAdmin token iss uses a multi-tenant authority shape (F12/A9).");
            return Task.CompletedTask;
        }

        var audiences = principal.FindAll("aud")
            .Concat(principal.FindAll(JwtClaims.Aud))
            .Select(c => c.Value)
            .ToList();
        if (options.ForbiddenAudiences is { Length: > 0 })
        {
            foreach (var forbidden in options.ForbiddenAudiences)
            {
                if (string.IsNullOrWhiteSpace(forbidden))
                    continue;
                if (audiences.Any(a => string.Equals(a, forbidden, StringComparison.OrdinalIgnoreCase)))
                {
                    context.Fail("PlatformAdmin token audience is a staff/storefront audience (F12/A9).");
                    return Task.CompletedTask;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(options.Audience) &&
            !audiences.Any(a => string.Equals(a, options.Audience.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            context.Fail("PlatformAdmin token audience does not match PlatformAdmin:Audience (F12/A9).");
            return Task.CompletedTask;
        }

        var azp = principal.FindFirst("azp")?.Value
                  ?? principal.FindFirst("appid")?.Value;
        if (!string.IsNullOrWhiteSpace(azp) && options.ForbiddenAuthorizedParties is { Length: > 0 })
        {
            if (options.ForbiddenAuthorizedParties.Any(f =>
                    !string.IsNullOrWhiteSpace(f) &&
                    string.Equals(f.Trim(), azp, StringComparison.OrdinalIgnoreCase)))
            {
                context.Fail("PlatformAdmin token azp/appid is a staff/storefront client (F12/A9).");
                return Task.CompletedTask;
            }
        }

        if (principal.FindFirst("StoreId") is not null)
        {
            context.Fail("PlatformAdmin principal must not carry StoreId (P2-2/A4).");
            return Task.CompletedTask;
        }

        // M4 / Architect M2 — groups overage fail closed (no Graph expansion). Explicit reject
        // when overage markers are present without a usable groups match for PlatformAdmin:GroupId.
        var groupId = options.GroupId?.Trim();
        var groupClaims = principal.FindAll(PlatformAdminAuthDefaults.GroupsClaimType).ToList();
        var inGroup = !string.IsNullOrEmpty(groupId) &&
                      groupClaims.Any(c => string.Equals(c.Value, groupId, StringComparison.OrdinalIgnoreCase));
        if (HasGroupsOverageMarker(principal) && !inGroup)
        {
            logger?.LogWarning(
                "PlatformAdmin token rejected: groups overage marker without usable groups match (path={Path}).",
                context.HttpContext.Request.Path.Value);
            context.Fail("PlatformAdmin token carries groups overage without a usable groups claim (no Graph).");
            return Task.CompletedTask;
        }

        if (principal.Identity is ClaimsIdentity identity &&
            !string.Equals(identity.AuthenticationType, PlatformAdminAuthDefaults.AuthenticationScheme, StringComparison.Ordinal))
        {
            var rebound = new ClaimsIdentity(
                identity.Claims,
                PlatformAdminAuthDefaults.AuthenticationScheme,
                identity.NameClaimType,
                identity.RoleClaimType);
            context.Principal = new ClaimsPrincipal(rebound);
        }

        return Task.CompletedTask;
    }

    public static bool HasGroupsOverageMarker(ClaimsPrincipal principal)
    {
        foreach (var claimType in PlatformAdminAuthDefaults.GroupsOverageClaimTypes)
        {
            if (principal.FindFirst(claimType) is not null)
                return true;
        }

        return false;
    }

    private static DateTime? TryReadIssuedAt(SecurityToken securityToken)
    {
        if (securityToken is JwtSecurityToken jwtSec)
        {
            // Prefer IssuedAt (IdentityModel 7+); fall back to raw iat seconds.
            if (jwtSec.Payload.IssuedAt != default)
                return DateTime.SpecifyKind(jwtSec.Payload.IssuedAt, DateTimeKind.Utc);
            if (jwtSec.Payload.TryGetValue(JwtClaims.Iat, out var raw))
            {
                if (raw is long l)
                    return DateTimeOffset.FromUnixTimeSeconds(l).UtcDateTime;
                if (raw is int i)
                    return DateTimeOffset.FromUnixTimeSeconds(i).UtcDateTime;
                if (raw is string s && long.TryParse(s, out var parsed))
                    return DateTimeOffset.FromUnixTimeSeconds(parsed).UtcDateTime;
            }
        }

        if (securityToken is JsonWebToken jwtWeb)
        {
            if (jwtWeb.TryGetPayloadValue<long>(JwtClaims.Iat, out var iatUnix))
                return DateTimeOffset.FromUnixTimeSeconds(iatUnix).UtcDateTime;
        }

        return null;
    }
}
