using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using FwdHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders;

namespace ArggonStores.Api.ForwardedHeaders;

public static class ForwardedHeadersExtensions
{
    /// <summary>
    /// Applies Forwarded Headers Middleware as the first middleware so that
    /// <c>Connection.RemoteIpAddress</c> reflects the real client when the
    /// request arrives through a trusted reverse proxy (Aspire dev proxy,
    /// Azure Container Apps ingress, nginx, ...).
    /// <para>
    /// Trusted proxies are read from the <c>ForwardedHeaders</c> configuration
    /// section: <c>KnownProxies</c> accepts a list of IP addresses or CIDR
    /// networks (e.g. "10.0.0.0/8"), <c>KnownNetworks</c> accepts CIDR networks,
    /// and <c>ForwardLimit</c> (default 1) is the number of trusted hops.
    /// Forwarded headers coming from any other source are ignored, so clients
    /// cannot spoof <c>X-Forwarded-For</c> to escape rate-limit partitions.
    /// </para>
    /// </summary>
    public static void UseAppForwardedHeaders(this WebApplication app)
    {
        var section = app.Configuration.GetSection("ForwardedHeaders");
        var knownProxyEntries = section.GetSection("KnownProxies").GetChildren()
            .Select(c => c.Value!).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
        var knownNetworkEntries = section.GetSection("KnownNetworks").GetChildren()
            .Select(c => c.Value!).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = FwdHeaders.XForwardedFor | FwdHeaders.XForwardedProto,
            ForwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1
        };

        // Clear the framework defaults (loopback network + IPv6 loopback) so
        // that ONLY the explicitly configured proxies are trusted — otherwise
        // a deployment behind no proxy would still honor spoofable headers
        // coming from the local machine.
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var entry in knownProxyEntries.Concat(knownNetworkEntries))
        {
            // Plain IP address → KnownProxies.
            if (IPAddress.TryParse(entry, out var ip))
            {
                options.KnownProxies.Add(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);
                continue;
            }

            // CIDR network (e.g. "10.0.0.0/8") → KnownIPNetworks.
            var slash = entry.IndexOf('/', StringComparison.Ordinal);
            if (slash > 0 && IPAddress.TryParse(entry[..slash], out var prefix) && int.TryParse(entry[(slash + 1)..], out var prefixLength))
            {
                var maxPrefix = prefix.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
                if (prefixLength >= 0 && prefixLength <= maxPrefix)
                {
                    options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefix, prefixLength));
                    continue;
                }
            }

            app.Logger.LogWarning(
                "ForwardedHeaders: invalid KnownProxies/KnownNetworks entry '{Entry}' was ignored. Expected an IP address or CIDR network.",
                entry);
        }

        if (options.KnownProxies.Count == 0 && options.KnownIPNetworks.Count == 0 && !app.Environment.IsDevelopment())
        {
            app.Logger.LogWarning(
                "ForwardedHeaders: no trusted proxies configured (ForwardedHeaders:KnownProxies/KnownNetworks). " +
                "X-Forwarded-For/X-Forwarded-Proto headers will be ignored and rate limiting will partition on the " +
                "direct connection IP. If this deployment sits behind a reverse proxy or ingress, configure the proxy " +
                "addresses or every client shares one rate-limit partition.");
        }

        app.UseForwardedHeaders(options);
    }
}
