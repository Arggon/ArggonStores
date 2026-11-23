using System.Xml.Linq;

namespace ArggonStores.Web.Tests;







public class RobotsSitemapTest
{
    private const string Apex = "https://arggonstores.com";
    private const string SitemapNamespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

    private static readonly string[] PublicRoutes =
    [
        "/marketplace",
        "/marketplace/stores",
        "/marketplace/planes",
        "/marketplace/start-selling",
        "/contact",
        "/help",
        "/privacy",
        "/terms",
        "/dpa",
    ];

    private static string LoadWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot");
        Assert.True(Directory.Exists(path), $"wwwroot not found at {path}");
        return path;
    }

    [Fact]
    public void RobotsTxt_ExistsAndDirectsCrawlers()
    {
        var path = Path.Combine(LoadWebRoot(), "robots.txt");
        Assert.True(File.Exists(path), $"robots.txt is missing at {path}");

        var text = File.ReadAllText(path);
        Assert.DoesNotContain("<html", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<!DOCTYPE", text, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("User-agent: *", text, StringComparison.Ordinal);
        Assert.Contains("Allow: /", text, StringComparison.Ordinal);

        Assert.Contains("Disallow: /pos", text, StringComparison.Ordinal);
        Assert.Contains("Disallow: /inventory", text, StringComparison.Ordinal);
        Assert.Contains("Disallow: /account/", text, StringComparison.Ordinal);
        Assert.Contains("Disallow: /not-found", text, StringComparison.Ordinal);
        Assert.Contains($"Sitemap: {Apex}/sitemap.xml", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SitemapXml_IsValidAndListsPublicRoutes()
    {
        var path = Path.Combine(LoadWebRoot(), "sitemap.xml");
        Assert.True(File.Exists(path), $"sitemap.xml is missing at {path}");

        var doc = XDocument.Load(path);
        var root = doc.Root;
        Assert.NotNull(root);
        Assert.Equal("urlset", root!.Name.LocalName);
        Assert.Equal(SitemapNamespace, root.Name.NamespaceName);

        var locations = root.Elements()
            .Where(e => e.Name.LocalName == "url")
            .Select(e => e.Elements().Single(x => x.Name.LocalName == "loc").Value.Trim())
            .ToList();
        Assert.NotEmpty(locations);

        foreach (var loc in locations)
        {
            Assert.True(Uri.TryCreate(loc, UriKind.Absolute, out var uri), $"sitemap loc is not absolute: {loc}");
            Assert.Equal("https", uri!.Scheme);
            Assert.Equal("arggonstores.com", uri.Host);
        }

        foreach (var route in PublicRoutes)
        {
            Assert.Contains(Apex + route, locations);
        }


        Assert.DoesNotContain(locations, loc => loc.Contains("/pos", StringComparison.Ordinal));
        Assert.DoesNotContain(locations, loc => loc.Contains("/inventory", StringComparison.Ordinal));
        Assert.DoesNotContain(locations, loc => loc.Contains("/account/", StringComparison.Ordinal));
        Assert.DoesNotContain(locations, loc => loc.Contains("/not-found", StringComparison.Ordinal));
    }
}
