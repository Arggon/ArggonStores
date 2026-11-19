namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// ADR-0010 F12 / F19 / F5 — PlatformAdmin Entra validation, kill switch, and step-up ACR.
/// Defaults fail-closed: <see cref="Enabled"/> is false until explicitly armed.
/// Tenant id / issuer / audience / group id come from config (never hardcoded secrets).
/// Config key for the admin Application Group object id is <c>PlatformAdmin:GroupId</c> (#1101 F3).
/// </summary>
public sealed class PlatformAdminOptions
{
    /// <summary>Kill switch (F19). When false, every admin endpoint returns 404.</summary>
    public bool Enabled { get; set; }

    /// <summary>Entra tenant id (GUID). Used to build the single-tenant authority and pin <c>tid</c>/<c>iss</c> (F12).</summary>
    public string TenantId { get; set; } = "";

    /// <summary>
    /// Optional override of the OpenID authority. When empty, derived as
    /// <c>https://login.microsoftonline.com/{TenantId}/v2.0</c>.
    /// Must never be a multi-tenant shape (<c>/common</c>, <c>/organizations</c>, <c>/consumers</c>).
    /// </summary>
    public string Authority { get; set; } = "";

    /// <summary>Dedicated admin API audience (app id URI or client id). Separate from staff/storefront (F12).</summary>
    public string Audience { get; set; } = "";

    /// <summary>
    /// Entra Application Group object id that grants PlatformAdmin (OID in the <c>groups</c> claim only —
    /// never a display name, never Graph backfill). Bound from <c>PlatformAdmin:GroupId</c>.
    /// </summary>
    public string GroupId { get; set; } = "";

    /// <summary>
    /// Staff / storefront JWT audiences that must be rejected on the admin scheme (foreign audience, F12 / A9).
    /// </summary>
    public string[] ForbiddenAudiences { get; set; } = ["ArggonStores"];

    /// <summary>
    /// Staff / storefront app ids (<c>azp</c>/<c>appid</c>) rejected on admin endpoints (F12).
    /// Empty by default until S2-apply records the live staff app id.
    /// </summary>
    public string[] ForbiddenAuthorizedParties { get; set; } = [];

    /// <summary>
    /// Conditional Access authentication-context id expected in the <c>acrs</c> claim (F4/F5).
    /// Placeholder until S2-apply: <c>acr:platformadmin-stepup</c>. Empty disables the ACR path
    /// (MFA <c>amr</c> alone can still satisfy RequireRecentStepUp).
    /// </summary>
    public string AuthenticationContext { get; set; } = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext;

    /// <summary>#1093 S4 / F15 — failed admin-audience auth attempts before lockout (per IP).</summary>
    public int AuthFailureLimit { get; set; } = 10;

    /// <summary>#1093 S4 / F15 — sliding window that counts auth failures.</summary>
    public int AuthFailureWindowMinutes { get; set; } = 15;

    /// <summary>#1093 S4 / F15 — how long an IP stays locked after crossing <see cref="AuthFailureLimit"/>.</summary>
    public int AuthLockoutMinutes { get; set; } = 15;


    /// <summary>Maximum allowed access-token lifetime (F6). Tokens with (exp − iat) above this are rejected.</summary>
    public static readonly TimeSpan MaxAccessTokenLifetime = TimeSpan.FromMinutes(15);

    /// <summary>Maximum age of <c>auth_time</c> for RequireRecentStepUp (F5). Matches the 15-minute window.</summary>
    public static readonly TimeSpan MaxStepUpAge = TimeSpan.FromMinutes(15);

    /// <summary>Clock skew applied to lifetime checks (F6). Kept small so a long-lived issuer cannot stretch validity.</summary>
    public static readonly TimeSpan AccessTokenClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Resolved single-tenant authority. Prefer <see cref="Authority"/> when set; otherwise derive from <see cref="TenantId"/>.
    /// </summary>
    public string ResolveAuthority()
    {
        if (!string.IsNullOrWhiteSpace(Authority))
            return Authority.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(TenantId))
            return "";

        return $"https://login.microsoftonline.com/{TenantId.Trim()}/v2.0";
    }

    /// <summary>Expected <c>iss</c> for Entra v2 access tokens for this tenant.</summary>
    public string ResolveIssuer() => ResolveAuthority();
}
