namespace ArggonStores.Web.Helpers;

/// <summary>
/// Defense in depth for the MercadoPago redirect (task-issue-42): before handing an
/// <c>init_point</c> to <c>NavigationManager.NavigateTo(forceLoad: true)</c>, the URL is
/// parsed with <see cref="Uri"/> and its Host is matched against an allowlist of
/// MercadoPago checkout hosts. A naive string Contains is not used, so lookalike hosts
/// (<c>mercadopago.com.evil.io</c>) and query strings mentioning the domain
/// (<c>evil.com?u=mercadopago.com</c>) are rejected. Host comparison is case-insensitive
/// (<see cref="Uri.Host"/> is already normalized to lowercase).
/// </summary>
public static class PaymentRedirectValidator
{
    private static readonly string[] AllowedHostSuffixes = [".mercadopago.com"];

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
        return host is "mercadopago.com" or "www.mercadopago.com" or "sandbox.mercadopago.com"
            || AllowedHostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
