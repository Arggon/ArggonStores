namespace ArggonStores.Shared.Payment;

/// <summary>
/// Defense in depth for Mercado Pago hosted-checkout URLs (#973 S3a Security P3 / task-issue-42).
/// Host must be an exact allowlisted apex or end with a known MP country-portal suffix.
/// Lookalike hosts and query-string domain mentions are rejected.
/// </summary>
public static class MercadoPagoInitPointValidator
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
            return false;

        if (uri.Scheme is not ("https" or "http"))
            return false;

        var host = uri.Host;
        return AllowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase)
            || AllowedHostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
