using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// ADR-0010 F5 / #1093 S3 — recent step-up on platform admin endpoints (default: all).
/// </summary>
public sealed class RequireRecentStepUpRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Requires <c>auth_time</c> within 15 minutes and MFA <c>amr</c> and/or a matching <c>acrs</c>
/// authentication-context claim (F4/F5 — OR). Bound to the PlatformAdmin scheme only.
/// Step-up claims are read from the admin identity only (Security P3-2).
/// </summary>
public sealed class RequireRecentStepUpAuthorizationHandler : AuthorizationHandler<RequireRecentStepUpRequirement>
{
    private readonly IOptionsMonitor<PlatformAdminOptions> _options;

    public RequireRecentStepUpAuthorizationHandler(IOptionsMonitor<PlatformAdminOptions> options)
    {
        _options = options;
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        RequireRecentStepUpRequirement requirement)
    {
        var opts = _options.CurrentValue;
        if (!opts.Enabled)
            return Task.CompletedTask;

        var user = context.User;
        if (user?.Identity?.IsAuthenticated != true)
            return Task.CompletedTask;

        var adminIdentity = user.Identities.FirstOrDefault(i =>
            i.IsAuthenticated &&
            string.Equals(i.AuthenticationType, PlatformAdminAuthDefaults.AuthenticationScheme, StringComparison.Ordinal));
        if (adminIdentity is null)
            return Task.CompletedTask;

        if (!TryGetAuthTimeUtc(adminIdentity, out var authTimeUtc))
            return Task.CompletedTask;

        var now = DateTime.UtcNow;
        var skew = PlatformAdminOptions.AccessTokenClockSkew;
        var maxAge = PlatformAdminOptions.MaxStepUpAge;
        // Future auth_time (beyond ClockSkew) fail-closed — clock skew / forged claim (A5).
        if (authTimeUtc - skew > now)
            return Task.CompletedTask;
        // Accept when age <= MaxStepUpAge + ClockSkew; reject strictly beyond that window.
        if (now - authTimeUtc > maxAge + skew)
            return Task.CompletedTask;

        // F5 — MFA amr OR matching ACR (ADR-0010 / Security #1108).
        var hasMfa = HasMfaAmr(adminIdentity);
        var hasAcr = HasMatchingAcr(adminIdentity, opts.AuthenticationContext);
        if (!hasMfa && !hasAcr)
            return Task.CompletedTask;

        context.Succeed(requirement);
        return Task.CompletedTask;
    }

    internal static bool TryGetAuthTimeUtc(ClaimsIdentity adminIdentity, out DateTime authTimeUtc)
    {
        authTimeUtc = default;
        var raw = adminIdentity.FindFirst(PlatformAdminAuthDefaults.AuthTimeClaimType)?.Value
                  ?? adminIdentity.FindFirst("http://schemas.microsoft.com/ws/2008/06/identity/claims/authenticationinstant")?.Value;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix))
        {
            authTimeUtc = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
            return true;
        }

        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
        {
            authTimeUtc = dto.UtcDateTime;
            return true;
        }

        return false;
    }

    internal static bool HasMfaAmr(ClaimsIdentity adminIdentity)
    {
        var values = EnumerateClaimValues(adminIdentity, PlatformAdminAuthDefaults.AmrClaimType)
            .Concat(EnumerateClaimValues(adminIdentity, PlatformAdminAuthDefaults.AmrClaimTypeMapped));
        foreach (var value in values)
        {
            foreach (var accepted in PlatformAdminAuthDefaults.AcceptedMfaAmrValues)
            {
                if (string.Equals(value, accepted, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    internal static bool HasMatchingAcr(ClaimsIdentity adminIdentity, string? authenticationContext)
    {
        var expected = authenticationContext?.Trim();
        if (string.IsNullOrEmpty(expected))
            return false;

        foreach (var value in EnumerateClaimValues(adminIdentity, PlatformAdminAuthDefaults.AcrsClaimType))
        {
            if (string.Equals(value, expected, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Entra may emit multi-value claims as repeated claim instances or as a JSON array string.
    /// Reads from the PlatformAdmin identity only (Security P3-2).
    /// </summary>
    private static IEnumerable<string> EnumerateClaimValues(ClaimsIdentity adminIdentity, string claimType)
    {
        foreach (var claim in adminIdentity.FindAll(claimType))
        {
            var raw = claim.Value?.Trim();
            if (string.IsNullOrEmpty(raw))
                continue;

            if (raw.StartsWith('[') && raw.EndsWith(']'))
            {
                string[]? parsed = null;
                try
                {
                    parsed = JsonSerializer.Deserialize<string[]>(raw);
                }
                catch (JsonException)
                {
                    // Fall through and yield the raw string.
                }

                if (parsed is not null)
                {
                    foreach (var item in parsed)
                    {
                        if (!string.IsNullOrWhiteSpace(item))
                            yield return item.Trim();
                    }

                    continue;
                }
            }

            yield return raw;
        }
    }
}
