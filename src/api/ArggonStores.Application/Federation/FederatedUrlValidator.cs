using System.Net;
using System.Net.Sockets;

namespace ArggonStores.Application.Federation;

public static class FederatedUrlValidator
{
    public static bool TryValidateStorefrontUrl(string? rawUrl, bool allowPrivateNetworks, out string normalizedUrl, out string error)
    {
        normalizedUrl = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            error = "PublicStorefrontUrl is required.";
            return false;
        }

        var trimmed = rawUrl.Trim();
        if (trimmed.Length > 500)
        {
            error = "PublicStorefrontUrl exceeds maximum length.";
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "PublicStorefrontUrl must be a valid absolute URL.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "PublicStorefrontUrl must not contain credentials.";
            return false;
        }

        if (allowPrivateNetworks)
        {
            if (uri.Scheme is not ("https" or "http"))
            {
                error = "PublicStorefrontUrl must use http or https.";
                return false;
            }
        }
        else
        {
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                error = "PublicStorefrontUrl must use https.";
                return false;
            }

            if (IsPrivateOrLocalHost(uri.Host))
            {
                error = "PublicStorefrontUrl must point to a public host.";
                return false;
            }
        }

        normalizedUrl = uri.AbsoluteUri.TrimEnd('/');
        return true;
    }

    private static bool IsPrivateOrLocalHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return true;

        var lowered = host.Trim().Trim('[', ']').ToLowerInvariant();
        if (lowered is "localhost" or "127.0.0.1" or "::1"
            || lowered.EndsWith(".local", StringComparison.Ordinal)
            || lowered.EndsWith(".localhost", StringComparison.Ordinal)
            || lowered.EndsWith(".internal", StringComparison.Ordinal))
        {
            return true;
        }

        if (!IPAddress.TryParse(lowered, out var ip))
            return false;

        if (IPAddress.IsLoopback(ip))
            return true;

        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ip.GetAddressBytes();
            return bytes[0] == 10
                || bytes[0] == 127
                || bytes[0] == 0
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127);
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.IsIPv6LinkLocal
                || ip.IsIPv6SiteLocal
                || ip.IsIPv6Multicast
                || (ip.GetAddressBytes()[0] & 0xfe) == 0xfc;
        }

        return true;
    }
}
