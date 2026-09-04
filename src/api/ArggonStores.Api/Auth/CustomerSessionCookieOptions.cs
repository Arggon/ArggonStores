namespace ArggonStores.Api.Auth;

/// <summary>
/// Configuration for the customer session (refresh-token) cookie — design D3/D4.
/// Bound from the <c>Authentication:CustomerCookie</c> configuration section. In
/// production the parent domain is provided through the AppHost
/// (user-secrets / environment), mirroring how <c>JWT_SECRET</c> flows.
/// </summary>
public class CustomerSessionCookieOptions
{
    public const string SectionName = "Authentication:CustomerCookie";

    /// <summary>Cookie name carrying the customer refresh token.</summary>
    public string CookieName { get; set; } = "arggonstores.customer.refresh";

    /// <summary>
    /// Parent domain shared by all storefront subdomains (e.g. "tienda.com"). The cookie
    /// Domain is set to ".{parent}". When empty or "localhost" the Domain attribute is
    /// omitted (host-only cookie) so local development keeps working.
    /// </summary>
    public string? ParentDomain { get; set; }

    /// <summary>Always true in production; HttpOnly keeps the token away from scripts.</summary>
    public bool HttpOnly { get; set; } = true;

    /// <summary>Always true in production; tests over plain HTTP may disable it.</summary>
    public bool Secure { get; set; } = true;

    /// <summary>Same-site storefronts share a registrable domain — Lax suffices (design D3).</summary>
    public SameSiteMode SameSite { get; set; } = SameSiteMode.Lax;

    /// <summary>
    /// Scope of the session cookie: only the customer account endpoints need to carry it.
    /// Deletion must use the same path to actually remove the cookie.
    /// </summary>
    public const string CookiePath = "/api/account";
}
