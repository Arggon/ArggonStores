namespace ArggonStores.Web.Helpers;

/// <summary>
/// Defense in depth for the MercadoPago redirect (task-issue-42): before handing an
/// <c>init_point</c> to <c>NavigationManager.NavigateTo(forceLoad: true)</c>, the URL is
/// parsed with <see cref="Uri"/> and its Host is matched against an allowlist of
/// MercadoPago checkout hosts. A naive string Contains is not used, so lookalike hosts
/// (<c>mercadopago.com.evil.io</c>, <c>mercadopago.com.ar.evil.io</c>) and query strings
/// mentioning the domain (<c>evil.com?u=mercadopago.com</c>) are rejected. Host
/// comparison is case-insensitive (<see cref="Uri.Host"/> is already normalized to
/// lowercase).
/// </summary>
/// <remarks>
/// Production (non-sandbox) <c>init_point</c> links are served from the country
/// checkout portals, not the base domain: Argentina's is
/// <c>https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=...</c>
/// (bug-paynow-country-tld-initpoint). The suffix list therefore carries each country
/// portal's TLD next to <c>.mercadopago.com</c>, and the exact-host list carries the
/// apex names for symmetry with the base domain's treatment.
/// </remarks>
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
