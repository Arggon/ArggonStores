namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// ADR-0010 §5 / #1093 S1: names for the dedicated PlatformAdmin Entra scheme and policy.
/// F18 — authorization is scheme-bound; never a <c>UserRole</c> / role-string check.
/// Authz contract: <c>groups</c> ∋ <c>PlatformAdmin:GroupId</c> (object id); never <c>roles</c> / <c>UserRole</c>.
/// F14 — admin API is Bearer-only (no cookie / interactive OIDC session in S1).
/// </summary>
public static class PlatformAdminAuthDefaults
{
    /// <summary>Authentication scheme that validates Entra tokens for the dedicated admin audience.</summary>
    public const string AuthenticationScheme = "PlatformAdmin";

    /// <summary>Authorization policy bound to <see cref="AuthenticationScheme"/> (F18).</summary>
    public const string PolicyName = "PlatformAdmin";

    /// <summary>Config section <c>PlatformAdmin</c>.</summary>
    public const string ConfigSection = "PlatformAdmin";

    /// <summary>Route prefix for every admin endpoint (kill switch + store-route reject).</summary>
    public const string RoutePrefix = "/api/platform-admin";

    /// <summary>Entra group object-id claim type (OIDC <c>groups</c>).</summary>
    public const string GroupsClaimType = "groups";

    /// <summary>Tenant id claim on Entra access tokens.</summary>
    public const string TenantIdClaimType = "tid";

    /// <summary>
    /// HMAC key used only when the host environment is Testing so integration tests exercise
    /// real signature + lifetime validation (Security P2 — not SignatureValidator / ValidateLifetime=false).
    /// Not a production secret.
    /// </summary>
    public const string TestingHmacKey = "ArggonStores_PlatformAdmin_TestSigningKey_256bit_Min!";

    /// <summary>Entra groups-overage marker claim types (fail closed — no Graph expansion).</summary>
    public static readonly string[] GroupsOverageClaimTypes =
    [
        "_claim_names",
        "_claim_sources",
        "hasgroups",
    ];
}
