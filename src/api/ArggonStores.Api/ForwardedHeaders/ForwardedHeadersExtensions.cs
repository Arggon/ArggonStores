using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using FwdHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders;

namespace ArggonStores.Api.ForwardedHeaders;

public static class ForwardedHeadersExtensions
{






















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





        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var entry in knownProxyEntries.Concat(knownNetworkEntries))
        {

            if (IPAddress.TryParse(entry, out var ip))
            {
                options.KnownProxies.Add(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);
                continue;
            }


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

        if (options.KnownProxies.Count == 0 && options.KnownIPNetworks.Count == 0)
        {
            const string noProxiesWarning =
                "ForwardedHeaders: no trusted proxies configured (ForwardedHeaders:KnownProxies/KnownNetworks). " +
                "X-Forwarded-For/X-Forwarded-Proto headers will be ignored and rate limiting will partition on the " +
                "direct connection IP. If this deployment sits behind a reverse proxy or ingress, configure the proxy " +
                "addresses or every client shares one rate-limit partition.";

            if (!app.Environment.IsDevelopment())
            {





                if (!section.GetValue<bool>("AllowMissingKnownProxies"))
                {
                    throw new InvalidOperationException(
                        noProxiesWarning +
                        " Startup is refused outside Development. Set ForwardedHeaders__KnownNetworks__0 " +
                        "(AppHost parameter 'forwarded-headers-known-networks') when running behind the ACA ingress, " +
                        "or set ForwardedHeaders:AllowMissingKnownProxies=true to acknowledge a direct-exposed deployment.");
                }
            }

            app.Logger.LogWarning("{Warning}", noProxiesWarning);
        }

        app.UseForwardedHeaders(options);
    }
}
