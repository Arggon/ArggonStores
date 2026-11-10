namespace ArggonStores.Api.Middleware;

public class SubdomainMiddleware
{
    private readonly RequestDelegate _next;
    private const string BaseDomain = "arggonstores.com";

    public SubdomainMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var host = context.Request.Host.Value;

        if (string.IsNullOrEmpty(host))
        {
            await _next(context);
            return;
        }

        if (IsExcludedHost(host))
        {
            await _next(context);
            return;
        }

        var subdomain = ExtractSubdomain(host);
        if (!string.IsNullOrEmpty(subdomain))
        {
            context.Items["StoreSubdomain"] = subdomain;
        }

        await _next(context);
    }

    private static bool IsExcludedHost(string host)
    {
        if (host.Contains("localhost")) return true;
        if (host.StartsWith("www.")) return true;
        // The API's own custom domain (api.arggonstores.com, domain step 2) is not a store:
        // "api" is a reserved subdomain, so skip the per-request store lookup.
        if (host.StartsWith("api.", StringComparison.OrdinalIgnoreCase)) return true;
        if (!host.EndsWith(BaseDomain) && !host.EndsWith($"localhost:") && !host.EndsWith("127.0.0.1")) return false;
        if (host.StartsWith("127.0.0.1") || host.Contains("localhost")) return true;
        var parts = host.Split('.');
        if (parts.Length <= 2) return true;
        return false;
    }

    private static string? ExtractSubdomain(string host)
    {
        if (host.EndsWith(BaseDomain))
        {
            var parts = host.TrimEnd('.').Split('.');
            if (parts.Length == 2)
            {
                return null;
            }
            return parts[0];
        }

        if (host.Contains("localhost"))
        {
            return null;
        }

        return null;
    }
}
