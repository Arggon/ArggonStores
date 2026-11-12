using System.Text.Json;

namespace ArggonStores.Web.Tests;

/// <summary>
/// task-arggonstores-com-seo-pwa optional hardening: a missing asset must 404
/// instead of being rewritten to <c>index.html</c> (which returned HTML for
/// <c>/robots.txt</c>, <c>/icon-512.png</c>, …), and the private app routes must
/// advertise <c>noindex</c> at the edge. The CSP is covered by
/// <see cref="StaticWebAppConfigTests"/> / <see cref="PaymentPageScriptIntegrityTests"/>.
/// </summary>
public class StaticWebAppSeoConfigTests
{
    private static JsonElement LoadConfig()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot", "staticwebapp.config.json");
        Assert.True(File.Exists(path), $"staticwebapp.config.json not found at {path}");

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    [Fact]
    public void NavigationFallback_ExcludesAssetExtensionsSoMissingFiles404()
    {
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("navigationFallback", out var fallback), "navigationFallback is missing");
        Assert.True(fallback.TryGetProperty("exclude", out var exclude), "navigationFallback.exclude is missing");
        Assert.Equal(JsonValueKind.Array, exclude.ValueKind);

        var patterns = exclude.EnumerateArray()
            .Select(p => p.GetString())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .ToList();
        Assert.NotEmpty(patterns);

        var joined = string.Join(" ", patterns);
        foreach (var extension in new[] { "png", "svg", "ico", "css", "js", "json", "woff2", "txt", "xml" })
        {
            Assert.Contains(extension, joined, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PrivateRoutes_SendXRobotsTagNoIndex()
    {
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("routes", out var routes), "routes array is missing");

        var configured = routes.EnumerateArray().ToList();
        foreach (var routePattern in new[] { "/pos", "/inventory*", "/account/*", "/not-found" })
        {
            var route = configured.FirstOrDefault(r =>
                r.TryGetProperty("route", out var value) && value.GetString() == routePattern);

            Assert.False(
                route.ValueKind == JsonValueKind.Undefined,
                $"no '{routePattern}' route is configured in staticwebapp.config.json");
            Assert.True(route.TryGetProperty("headers", out var headers), $"'{routePattern}' must set response headers");
            Assert.True(headers.TryGetProperty("X-Robots-Tag", out var robots), $"'{routePattern}' must set X-Robots-Tag");
            Assert.Contains("noindex", robots.GetString()!, StringComparison.Ordinal);
        }
    }
}
