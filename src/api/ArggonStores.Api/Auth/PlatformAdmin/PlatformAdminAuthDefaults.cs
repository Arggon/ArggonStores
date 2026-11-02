namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// ADR-0010 §5 / #1093 S1: names for the dedicated PlatformAdmin Entra scheme and policy.
/// F18 — authorization is scheme-bound; never a <c>UserRole</c> / role-string check.
/// Authz contract: <c>groups</c> ∋ <c>PlatformAdmin:GroupId</c> (object id); never <c>roles</c> / <c>UserRole</c>.
/// F14 — admin API is Bearer-only (no cookie / interactive OIDC session).
/// S3 — <see cref="RequireRecentStepUpPolicyName"/> enforces F5 step-up on admin endpoints.
/// </summary>
public static class PlatformAdminAuthDefaults
{
    /// <summary>Authentication scheme that validates Entra tokens for the dedicated admin audience.</summary>
    public const string AuthenticationScheme = "PlatformAdmin";

    /// <summary>Authorization policy bound to <see cref="AuthenticationScheme"/> (F18).</summary>
    public const string PolicyName = "PlatformAdmin";

    /// <summary>Authorization policy for recent MFA / ACR step-up (F5 / #1093 S3).</summary>
    public const string RequireRecentStepUpPolicyName = "RequireRecentStepUp";

    /// <summary>Config section <c>PlatformAdmin</c>.</summary>
    public const string ConfigSection = "PlatformAdmin";

    /// <summary>Route prefix for every admin endpoint (kill switch + store-route reject).</summary>
    public const string RoutePrefix = "/api/platform-admin";

    /// <summary>Entra group object-id claim type (OIDC <c>groups</c>).</summary>
    public const string GroupsClaimType = "groups";

    /// <summary>Entra object id claim (<c>oid</c>).</summary>
    public const string ObjectIdClaimType = "oid";

    /// <summary>Mapped inbound form of <c>oid</c> when <c>MapInboundClaims</c> is enabled.</summary>
    public const string ObjectIdClaimTypeMapped = "http://schemas.microsoft.com/identity/claims/objectidentifier";


    /// <summary>Tenant id claim on Entra access tokens.</summary>
    public const string TenantIdClaimType = "tid";

    /// <summary>Mapped inbound form of <c>tid</c> when <c>MapInboundClaims</c> is enabled.</summary>
    public const string TenantIdClaimTypeMapped = "http://schemas.microsoft.com/identity/claims/tenantid";

    /// <summary>OIDC authentication-time claim (unix seconds) for F5 step-up age.</summary>
    public const string AuthTimeClaimType = "auth_time";

    /// <summary>OIDC authentication-methods reference claim (MFA evidence).</summary>
    public const string AmrClaimType = "amr";

    /// <summary>
    /// Legacy / inbound-mapped <c>amr</c> claim type used by some JWT handlers
    /// (<c>MapInboundClaims</c>).
    /// </summary>
    public const string AmrClaimTypeMapped = "http://schemas.microsoft.com/claims/authnmethodsreferences";

    /// <summary>Entra authentication-context class references claim (CA ACR).</summary>
    public const string AcrsClaimType = "acrs";

    /// <summary>
    /// Accepted <c>amr</c> values that count as MFA / phishing-resistant MFA evidence (F5).
    /// <c>mfa</c> is Entra's aggregate; <c>fido</c> / <c>ngcmfa</c> are phishing-resistant methods.
    /// </summary>
    public static readonly string[] AcceptedMfaAmrValues = ["mfa", "fido", "ngcmfa"];

    /// <summary>Default / placeholder ACR id until S2-apply records the live id (F4 decision 5).</summary>
    public const string PlaceholderAuthenticationContext = "acr:platformadmin-stepup";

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
