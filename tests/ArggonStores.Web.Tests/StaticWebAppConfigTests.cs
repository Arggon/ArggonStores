using System.Text.Json;

namespace ArggonStores.Web.Tests;








public class StaticWebAppConfigTests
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


        Assert.Contains("default-src 'self'", value);
        Assert.Contains("script-src", value);
        Assert.Contains("'wasm-unsafe-eval'", value);
        Assert.Contains("https://sdk.mercadopago.com", value);



        Assert.Contains("https://http2.mlstatic.com", value);
        Assert.Contains("connect-src", value);

        var connectSrc = value!.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Single(d => d.StartsWith("connect-src", StringComparison.Ordinal));
        Assert.DoesNotContain("https:", connectSrc.Replace("https://", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void ImgSrc_AllowsTheApiOriginsThatServeProductImages()
    {







        var config = LoadConfig();
        Assert.True(config.TryGetProperty("globalHeaders", out var globalHeaders));
        Assert.True(globalHeaders.TryGetProperty("Content-Security-Policy", out var csp));

        var imgSrc = csp.GetString()!.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Single(d => d.StartsWith("img-src", StringComparison.Ordinal));

        Assert.Contains("https://api.arggonstores.com", imgSrc);

        Assert.Contains("https://*.azurecontainerapps.io", imgSrc);

        Assert.Contains("data:", imgSrc);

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





        var config = LoadConfig();
        Assert.True(config.TryGetProperty("globalHeaders", out var globalHeaders));
        Assert.False(
            globalHeaders.TryGetProperty("Strict-Transport-Security", out _),
            "Do not set Strict-Transport-Security in staticwebapp.config.json; the SWA edge already sends it.");
    }

    [Fact]
    public void AcuerdoRoute_SendsXRobotsTagNoIndexWhileDraft()
    {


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
