using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// F12 / A9 — refuse multi-tenant authority shapes at startup whenever Authority or TenantId is set.
/// When <see cref="PlatformAdminOptions.Enabled"/> is true, also require TenantId, Audience and GroupId (GUID).
/// </summary>
public sealed class PlatformAdminOptionsValidator : IValidateOptions<PlatformAdminOptions>
{
    public static readonly string[] ForbiddenAuthoritySegments =
    [
        "/common",
        "/organizations",
        "/consumers",
    ];

    public ValidateOptionsResult Validate(string? name, PlatformAdminOptions options)
    {
        var failures = new List<string>();

        var authority = options.ResolveAuthority();
        if (!string.IsNullOrWhiteSpace(authority) && IsMultiTenantAuthority(authority))
        {
            failures.Add(
                "PlatformAdmin:Authority must be a single-tenant Entra authority " +
                "(https://login.microsoftonline.com/{tid}/v2.0). " +
                "Multi-tenant shapes /common, /organizations and /consumers are forbidden (ADR-0010 F12 / A9).");
        }

        if (!string.IsNullOrWhiteSpace(options.Authority) && IsMultiTenantAuthority(options.Authority))
        {
            // Explicit Authority alone (even without TenantId) must fail closed.
            if (failures.Count == 0)
            {
                failures.Add(
                    "PlatformAdmin:Authority must be a single-tenant Entra authority. " +
                    "Multi-tenant shapes /common, /organizations and /consumers are forbidden (ADR-0010 F12 / A9).");
            }
        }

        if (options.Enabled)
        {
            if (string.IsNullOrWhiteSpace(options.TenantId))
                failures.Add("PlatformAdmin:TenantId is required when PlatformAdmin:Enabled is true (F12).");
            if (string.IsNullOrWhiteSpace(options.Audience))
                failures.Add("PlatformAdmin:Audience is required when PlatformAdmin:Enabled is true (F12).");
            if (string.IsNullOrWhiteSpace(options.GroupId))
            {
                failures.Add("PlatformAdmin:GroupId is required when PlatformAdmin:Enabled is true (F18 / #1101).");
            }
            else if (!Guid.TryParse(options.GroupId.Trim(), out _))
            {
                failures.Add(
                    "PlatformAdmin:GroupId must be an Entra group object id (GUID), not a display name (#1101).");
            }

            if (string.IsNullOrWhiteSpace(authority))
                failures.Add("PlatformAdmin:Authority could not be resolved when PlatformAdmin:Enabled is true (F12).");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    public static bool IsMultiTenantAuthority(string authority)
    {
        var normalized = authority.Trim().TrimEnd('/').ToLowerInvariant();
        return ForbiddenAuthoritySegments.Any(segment =>
            normalized.Contains(segment, StringComparison.Ordinal));
    }
}
