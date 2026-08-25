namespace ArggonStores.Shared.Store;

/// <summary>
/// URL returned by the OAuth onboarding endpoint that a Manager opens to link
/// the store's MercadoPago seller account (design D2). Never carries secrets.
/// </summary>
public record MercadoPagoOAuthAuthorizationUrlDto
{
    public string AuthorizationUrl { get; init; } = string.Empty;
}
