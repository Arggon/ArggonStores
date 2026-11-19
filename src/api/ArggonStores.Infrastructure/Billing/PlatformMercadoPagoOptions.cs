namespace ArggonStores.Infrastructure.Billing;

/// <summary>
/// Platform MP credentials for seller subscription preapprovals (#973 Slice 3a).
/// Distinct config section from per-store OAuth tokens (shopper checkout) and from
/// <c>MercadoPagoApplication</c> (OAuth marketplace ClientId/Secret + AccessToken for
/// <c>GET /users/me</c>). Bound from <c>PlatformMercadoPago</c> and/or env
/// <c>MERCADOPAGO_PLATFORM_ACCESS_TOKEN</c> / <c>MERCADOPAGO_WEBHOOK_SECRET</c>
/// (AppHost Parameters:mercadopago-platform-access-token / mercadopago-webhook-secret).
/// Never fall back to <c>MercadoPagoApplication:AccessToken</c> (Architect H2). Never log values.
/// </summary>
public sealed class PlatformMercadoPagoOptions
{
    public const string SectionName = "PlatformMercadoPago";

    /// <summary>Platform account Access Token (sandbox or prod). Empty until Gonzalo sets secrets.</summary>
    public string AccessToken { get; set; } = "";

    /// <summary>
    /// Application-level webhook secret (HMAC for subscription notifications in Slice 3b).
    /// Same Parameter as AppHost <c>mercadopago-webhook-secret</c> / ADO <c>MERCADOPAGO_WEBHOOK_SECRET</c>.
    /// </summary>
    public string WebhookSecret { get; set; } = "";

    /// <summary>
    /// When true, prefer <c>SandboxInitPoint</c> from MP create responses.
    /// Defaults true so local/dev never send owners to live checkout without an explicit flip.
    /// </summary>
    public bool UseSandbox { get; set; } = true;

    /// <summary>
    /// #1220: when <see cref="UseSandbox"/> is false, live arrepentimiento refunds still require this
    /// latch (copied from Billing:ArrepentimientoLiveRefundsEnabled at startup). Default false.
    /// </summary>
    public bool AllowLiveArrepentimientoRefunds { get; set; }
}
