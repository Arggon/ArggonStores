namespace ArggonStores.Web.Helpers;



















public static class PaymentRedirectValidator
{
    private static readonly string[] AllowedHostSuffixes =
    [
        ".mercadopago.com",
        ".mercadopago.com.ar",
        ".mercadopago.com.br",
        ".mercadopago.com.mx",
        ".mercadopago.com.co",
        ".mercadopago.com.pe",
        ".mercadopago.com.uy",
        ".mercadopago.cl",
    ];

    private static readonly string[] AllowedHosts =
    [
        "mercadopago.com",
        "www.mercadopago.com",
        "sandbox.mercadopago.com",
        "mercadopago.com.ar",
        "mercadopago.com.br",
        "mercadopago.com.mx",
        "mercadopago.com.co",
        "mercadopago.com.pe",
        "mercadopago.com.uy",
        "mercadopago.cl",
    ];

    public static bool IsAllowedInitPoint(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme is not ("https" or "http"))
        {
            return false;
        }

        var host = uri.Host;
        return AllowedHosts.Contains(host)
            || AllowedHostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
