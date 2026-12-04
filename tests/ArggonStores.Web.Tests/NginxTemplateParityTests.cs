using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

public class NginxTemplateParityTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string WebPath(params string[] parts) => Path.Combine([RepoRoot(), "src", "blazor", "ArggonStores.Web", .. parts]);

    private static JsonElement LoadStaticWebAppConfig()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "tests", "ArggonStores.Web.Tests", "Fixtures", "web-served-headers.json");
        Assert.True(File.Exists(path), $"web-served-headers.json not found at {path}");

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    private static string RenderSecuritySnippet(string apiOrigin, string extraOrigins, bool secure = true)
    {
        var template = File.ReadAllText(WebPath("docker", "templates", "security.conf.template"));
        return template
            .Replace("${API_ORIGIN}", apiOrigin, StringComparison.Ordinal)
            .Replace("${CSP_EXTRA_ORIGINS}", extraOrigins, StringComparison.Ordinal)
            .Replace("${CSP_UPGRADE_INSECURE}", secure ? " upgrade-insecure-requests" : string.Empty, StringComparison.Ordinal);
    }

    private static string RenderedCsp(string snippet)
    {
        var match = Regex.Match(snippet, "add_header Content-Security-Policy \"(?<csp>[^\"]*)\"");
        Assert.True(match.Success, "the security snippet must add the Content-Security-Policy header");
        return match.Groups["csp"].Value;
    }

    private static string LocationBody(string modifier, string path)
    {
        var template = File.ReadAllText(WebPath("docker", "templates", "default.conf.template"));
        var pattern = Regex.Escape($"location {modifier} {path} {{") + @"\s*(?<body>.*?)\}";
        var match = Regex.Match(template, pattern, RegexOptions.Singleline);
        Assert.True(match.Success, $"the nginx template has no `location {modifier} {path}` block");
        return match.Groups["body"].Value;
    }

    [Fact]
    public void SecuritySnippet_RendersTheProductionContentSecurityPolicy()
    {
        var config = LoadStaticWebAppConfig();
        var expected = config.GetProperty("globalHeaders").GetProperty("Content-Security-Policy").GetString();

        var rendered = RenderedCsp(RenderSecuritySnippet("https://api.arggonstores.com", extraOrigins: ""));

        Assert.Equal(expected, rendered);
    }

    [Fact]
    public void SecuritySnippet_ExtraOriginsJoinImgAndConnectSources()
    {
        var rendered = RenderedCsp(RenderSecuritySnippet("https://api.ejemplo.com", " https://otro.ejemplo.com"));

        Assert.Contains("img-src 'self' data: https://api.ejemplo.com https://otro.ejemplo.com https://http2.mlstatic.com;", rendered, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self' https://api.ejemplo.com https://otro.ejemplo.com https://api.mercadopago.com", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void SecuritySnippet_DoesNotUpgradeRequestsWhenTheApiOriginIsNotHttps()
    {
        var rendered = RenderedCsp(RenderSecuritySnippet("http://localhost:5000", extraOrigins: "", secure: false));

        Assert.DoesNotContain("upgrade-insecure-requests", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void SecuritySnippet_KeepsTheHeadersProductionSends()
    {
        var snippet = File.ReadAllText(WebPath("docker", "templates", "security.conf.template"));

        Assert.Contains("add_header Referrer-Policy \"strict-origin\" always;", snippet, StringComparison.Ordinal);
        Assert.Contains("add_header X-Content-Type-Options \"nosniff\"", snippet, StringComparison.Ordinal);
        Assert.Contains("add_header Strict-Transport-Security \"max-age=10886400; includeSubDomains; preload\"", snippet, StringComparison.Ordinal);
    }

    [Fact]
    public void SecuritySnippet_LetsTheBrowserTellTheApiTheOriginOfTheStore()
    {
        var snippet = File.ReadAllText(WebPath("docker", "templates", "security.conf.template"));
        var policy = Regex.Match(snippet, "add_header Referrer-Policy \"(?<policy>[^\"]+)\"");

        Assert.True(policy.Success, "the security snippet must add the Referrer-Policy header");
        var value = policy.Groups["policy"].Value;
        Assert.NotEqual("same-origin", value, StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual("no-referrer", value, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void NavigationFallback_ExcludedPathsReturnNotFoundInsteadOfTheAppShell()
    {
        var config = LoadStaticWebAppConfig();
        var template = File.ReadAllText(WebPath("docker", "templates", "default.conf.template"));
        var excluded = config.GetProperty("navigationFallback").GetProperty("exclude").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToList();

        var extensions = Regex.Match(template, @"location ~\* \\\.\((?<ext>[a-z0-9|]+)\)\$").Groups["ext"].Value.Split('|');
        foreach (var pattern in excluded.Where(p => p.StartsWith("/*.", StringComparison.Ordinal)))
        {
            var wanted = Regex.Match(pattern, @"\{(?<ext>[a-z0-9|,]+)\}").Groups["ext"].Value.Split('|', ',');
            Assert.All(wanted, ext => Assert.Contains(ext, extensions));
        }

        foreach (var prefix in excluded.Where(p => p != "/*.{png,svg,ico,css,js,json,woff2,txt,xml}"))
        {
            var body = LocationBody("^~", prefix.TrimEnd('*'));
            Assert.Contains("try_files $uri =404;", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Routes_BecomeLocationsWithTheSameHeadersAndRedirects()
    {
        var config = LoadStaticWebAppConfig();
        foreach (var route in config.GetProperty("routes").EnumerateArray())
        {
            var pattern = route.GetProperty("route").GetString()!;
            var (modifier, path) = pattern.EndsWith('*')
                ? ("^~", pattern.TrimEnd('*'))
                : ("=", pattern);
            var body = LocationBody(modifier, path);

            if (route.TryGetProperty("redirect", out var redirect))
            {
                Assert.Contains($"return {route.GetProperty("statusCode").GetInt32()} /{redirect.GetString()!.TrimStart('/')};", body, StringComparison.Ordinal);
                continue;
            }

            Assert.EndsWith("=404;", body.Trim(), StringComparison.Ordinal);
            foreach (var header in route.GetProperty("headers").EnumerateObject())
            {
                Assert.Contains($"add_header {header.Name} \"{header.Value.GetString()}\";", body, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Routes_WithoutFilesServeTheAppShellInsideTheLocation()
    {
        var body = LocationBody("=", "/pos");

        Assert.Contains("try_files $uri /index.html =404;", body, StringComparison.Ordinal);
        Assert.DoesNotContain("try_files $uri $uri/ /index.html;", body, StringComparison.Ordinal);
    }

    [Fact]
    public void AppSettings_IsNeverServedFromAStaleCompressedSibling()
    {
        var entrypoint = File.ReadAllText(WebPath("docker", "entrypoint.sh"));

        Assert.Contains("> \"$html/appsettings.Production.json\"", entrypoint, StringComparison.Ordinal);
        Assert.Contains("\"$html/appsettings.json.br\" \"$html/appsettings.json.gz\"", entrypoint, StringComparison.Ordinal);
        Assert.Contains("\"$html/appsettings.Production.json.br\" \"$html/appsettings.Production.json.gz\"", entrypoint, StringComparison.Ordinal);
        Assert.Contains("export API_ORIGIN CSP_EXTRA_ORIGINS CSP_UPGRADE_INSECURE", entrypoint, StringComparison.Ordinal);
        Assert.Contains("try_files $uri =404;", LocationBody("=", "/appsettings.json"), StringComparison.Ordinal);
        Assert.Contains("add_header Cache-Control \"no-store\";", LocationBody("=", "/appsettings.json"), StringComparison.Ordinal);
    }

    [Fact]
    public void Dockerfile_InstallsTheTemplatesAndNoStaleDefaultSite()
    {
        var dockerfile = File.ReadAllText(WebPath("Dockerfile"));

        Assert.Contains("COPY src/blazor/ArggonStores.Web/docker/templates/ /etc/nginx/arggonstores/", dockerfile, StringComparison.Ordinal);
        Assert.Contains("rm /etc/nginx/conf.d/default.conf", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("docker/nginx.conf", dockerfile, StringComparison.Ordinal);
        Assert.False(File.Exists(WebPath("docker", "nginx.conf")));
    }
}
