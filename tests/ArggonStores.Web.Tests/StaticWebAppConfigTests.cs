using System.Text.Json;

namespace ArggonStores.Web.Tests;

/// <summary>
/// Deterministic assertions on <c>wwwroot/staticwebapp.config.json</c> so that
/// regressions in the security headers SWA serves (CSP) and the font caching
/// route are caught by the regular test suite — no SWA emulator required.
/// CI additionally asserts the headers as actually served (SWA CLI + curl);
/// these tests cover the committed configuration itself.
/// </summary>
public class StaticWebAppConfigTests
{
    private static JsonElement LoadConfig()
    {
        // Walk up from the test assembly location to the repo root, then into
        // the Web project's wwwroot. This keeps working both locally and in CI
        // regardless of the test output layout.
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
    public void GlobalHeaders_ContainContentSecurityPolicy()
    {
        var config = LoadConfig();
        Assert.True(
            config.TryGetProperty("globalHeaders", out var globalHeaders),
            "globalHeaders are missing from staticwebapp.config.json");
        Assert.True(
            globalHeaders.TryGetProperty("Content-Security-Policy", out var csp),
            "globalHeaders.Content-Security-Policy is missing from staticwebapp.config.json");

        var value = csp.GetString();
        Assert.False(string.IsNullOrWhiteSpace(value), "Content-Security-Policy must not be empty");

        // Key directives guarding the WASM POS + MercadoPago integration.
        Assert.Contains("default-src 'self'", value);
        Assert.Contains("script-src", value);
        Assert.Contains("'wasm-unsafe-eval'", value);
        Assert.Contains("https://sdk.mercadopago.com", value);
        // The Card Brick bundle/i18n and its logos are served from MP's asset CDN;
        // absent since #980 and blocked the Brick in production
        // (bug-pos-production-mercado-pago-card-brick-blocked-by-csp).
        Assert.Contains("https://http2.mlstatic.com", value);
        Assert.Contains("connect-src", value);
        // connect-src must not fall back to a bare https: scheme (any origin).
        var connectSrc = value!.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Single(d => d.StartsWith("connect-src", StringComparison.Ordinal));
        Assert.DoesNotContain("https:", connectSrc.Replace("https://", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void ImgSrc_AllowsTheApiOriginsThatServeProductImages()
    {
        // ADR-0014: product images are anonymous cross-origin <img> requests against
        // the API (GET /api/product-images/{id}), not same-origin assets of this WASM
        // host, so the strict CSP must allow the same API origins connect-src already
        // trusts. Without them the browser blocks every product image in production
        // (bug-product-images-blocked-by-csp-in-production): the storefront detail
        // carousel, the catalog cards and the POS product modal render no image and
        // the console fills with CSP violations.
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("globalHeaders", out var globalHeaders));
        Assert.True(globalHeaders.TryGetProperty("Content-Security-Policy", out var csp));

        var imgSrc = csp.GetString()!.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Single(d => d.StartsWith("img-src", StringComparison.Ordinal));

        Assert.Contains("https://api.arggonstores.com", imgSrc);
        // Preview/ACA deployments serve the API from the container-apps wildcard.
        Assert.Contains("https://*.azurecontainerapps.io", imgSrc);
        // The seller form previews a pending upload as a data: URL before it exists server-side.
        Assert.Contains("data:", imgSrc);
        // Never a bare https: scheme: product images are one origin class, not any origin.
        Assert.DoesNotContain("https:", imgSrc.Replace("https://", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void FontsRoute_ServesImmutableCacheControl()
    {
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("routes", out var routes), "routes array is missing");

        var fontsRoute = routes.EnumerateArray()
            .FirstOrDefault(r => r.TryGetProperty("route", out var route) && route.GetString() == "/fonts/*");

        Assert.False(
            fontsRoute.ValueKind == JsonValueKind.Undefined,
            "no /fonts/* route is configured");
        Assert.True(
            fontsRoute.TryGetProperty("headers", out var headers),
            "/fonts/* route must set response headers");
        Assert.True(
            headers.TryGetProperty("Cache-Control", out var cacheControl),
            "/fonts/* route must set a Cache-Control header");

        var value = cacheControl.GetString();
        Assert.Contains("public", value);
        Assert.Contains("max-age=31536000", value);
        Assert.Contains("immutable", value);
    }

    [Fact]
    public void LegacyAccountLoginRoute_PermanentlyRedirectsToUnifiedLogin()
    {
        // spec unified-login-marketplace-header-140: the retired /account/login URL
        // must keep working for deployed deep links via a permanent (301) edge
        // redirect; the in-app SPA case is covered by the AccountLogin redirect test.
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("routes", out var routes), "routes array is missing");

        var legacyRoute = routes.EnumerateArray()
            .FirstOrDefault(r => r.TryGetProperty("route", out var route) && route.GetString() == "/account/login");

        Assert.False(
            legacyRoute.ValueKind == JsonValueKind.Undefined,
            "no /account/login redirect route is configured");
        Assert.True(
            legacyRoute.TryGetProperty("redirect", out var redirect) && redirect.GetString() == "/login",
            "/account/login must redirect to /login");
        Assert.True(
            legacyRoute.TryGetProperty("statusCode", out var statusCode) && statusCode.GetInt32() == 301,
            "/account/login redirect must be permanent (301)");
    }

    [Fact]
    public void GlobalHeaders_DoNotDeclareHsts_EdgeEnforcesIt()
    {
        // #982: Azure Static Web Apps already sends
        // Strict-Transport-Security: max-age=10886400; includeSubDomains; preload on every HTTPS
        // response. Declaring it again in globalHeaders would risk a duplicate STS header.
        // Documented in ArggonManager/docs/azure-deploy.md; CI asserts via post-deploy-smoke hsts
        // with SMOKE_SWA_FQDN when operators opt in.
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("globalHeaders", out var globalHeaders));
        Assert.False(
            globalHeaders.TryGetProperty("Strict-Transport-Security", out _),
            "Do not set Strict-Transport-Security in staticwebapp.config.json; the SWA edge already sends it.");
    }

    [Fact]
    public void AcuerdoRoute_SendsXRobotsTagNoIndexWhileDraft()
    {
        // QA #1120: document response for /acuerdo must advertise noindex while the
        // Merchant Agreement remains a draft. Remove this route header when published.
        var config = LoadConfig();
        Assert.True(config.TryGetProperty("routes", out var routes), "routes array is missing");

        var acuerdo = routes.EnumerateArray()
            .FirstOrDefault(r => r.TryGetProperty("route", out var route) && route.GetString() == "/acuerdo");

        Assert.False(
            acuerdo.ValueKind == JsonValueKind.Undefined,
            "no /acuerdo route is configured");
        Assert.True(
            acuerdo.TryGetProperty("headers", out var headers),
            "/acuerdo route must set response headers");
        Assert.True(
            headers.TryGetProperty("X-Robots-Tag", out var robots),
            "/acuerdo route must set X-Robots-Tag");
        Assert.Equal("noindex, nofollow", robots.GetString());
    }

}
