namespace ArggonStores.Domain.Configuration;

/// <summary>
/// Platform-wide MercadoPago marketplace application credentials used by the
/// seller OAuth onboarding flow (design D2). These are NOT per-store
/// credentials: they identify the ArggonStores marketplace app to MercadoPago
/// and replace the global credential role of the deprecated
/// <see cref="PosSettings.MercadoPago"/> block. Secrets are supplied via
/// configuration (appsettings / AppHost user-secrets / ACA secret references).
/// </summary>
public class MercadoPagoApplicationSettings
{
    /// <summary>Marketplace application client id (APP_ID).</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>Marketplace application client secret (APP_SECRET).</summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// Static redirect URI registered for the OAuth callback. MercadoPago requires
    /// it to match exactly the "Redirect URL" configured for the app, so it must
    /// NOT contain a per-store placeholder; the store being linked is carried back
    /// through the OAuth <c>state</c> parameter instead
    /// (e.g. <c>http://localhost:5000/api/stores/settings/mercadopago/oauth/callback</c>).
    /// </summary>
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>
    /// Platform account access token used to resolve the seller country when
    /// building authorization URLs (the SDK calls <c>GET /users/me</c> with it).
    /// Optional: when empty the authorization URL endpoint reports an error.
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>
    /// When true, the OAuth code exchange and token refresh request sandbox
    /// credentials by sending test_token=true to POST /oauth/token (the official
    /// MercadoPago mechanism). Local/dev must use this so test cards approve;
    /// production must keep it false so real sellers link with live credentials.
    /// </summary>
    public bool UseTestToken { get; set; }

    /// <summary>Where to redirect the Manager's browser after a successful code exchange.</summary>
    public string OAuthSuccessRedirectUri { get; set; } = "/inventory/store-settings";

    /// <summary>Where to redirect the Manager's browser when the code exchange fails.</summary>
    public string OAuthFailureRedirectUri { get; set; } = "/inventory/store-settings";
}
