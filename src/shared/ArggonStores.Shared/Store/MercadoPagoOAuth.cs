namespace ArggonStores.Shared.Store;

/// <summary>
/// URL returned by the OAuth onboarding authorize endpoint (design D2, Security #724): the
/// API-relative one-time start URL (<c>/api/stores/{id}/settings/mercadopago/oauth/start?ticket=…</c>,
/// single use, 60 s) that the POS opens with a top-level navigation; the API then redirects to
/// MercadoPago. Never carries secrets.
/// </summary>
public record MercadoPagoOAuthAuthorizationUrlDto
{
    public string AuthorizationUrl { get; init; } = string.Empty;
}
