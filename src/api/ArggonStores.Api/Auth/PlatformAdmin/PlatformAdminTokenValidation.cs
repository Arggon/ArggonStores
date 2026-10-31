using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// F12 / A9 — pin tid/iss/aud and reject staff azp on every PlatformAdmin token.
/// Also rejects StoreId on the admin principal at the token gate (A4 fail-closed).
/// </summary>
public static class PlatformAdminTokenValidation
{
    public static Task OnTokenValidated(TokenValidatedContext context)
    {
        var options = context.HttpContext.RequestServices
            .GetRequiredService<IOptions<PlatformAdminOptions>>().Value;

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
                     ?? principal.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Iss)?.Value;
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

        // Audience: JwtBearer ValidAudience already checked; also reject forbidden staff audiences on the principal.
        var audiences = principal.FindAll("aud")
            .Concat(principal.FindAll(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Aud))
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
            // When JwtBearer ValidateAudience is on this is redundant; keeps Testing SignatureValidator honest.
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

        // A4 — fail closed if StoreId appears on an admin token.
        if (principal.FindFirst("StoreId") is not null)
        {
            context.Fail("PlatformAdmin principal must not carry StoreId (P2-2/A4).");
            return Task.CompletedTask;
        }

        // Ensure AuthenticationType is the PlatformAdmin scheme so the policy can bind to it (F18).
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
}
