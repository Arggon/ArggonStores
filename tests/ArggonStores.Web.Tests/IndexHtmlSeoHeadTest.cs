using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

/// <summary>
/// task-arggonstores-com-seo-pwa: search/social identity on the public storefront.
/// The SWA serves one static shell for every route (no prerender/SSR), so these
/// <c>index.html</c> tags are exactly what search engines and social scraper bots
/// see without executing Blazor. The public origin must match
/// <c>PUBLIC_ORIGIN</c> in <c>js/canonical-host.js</c>.
/// </summary>
public class IndexHtmlSeoHeadTest
{
    private const string Apex = "https://arggonstores.com";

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

    /// <summary>Everything inside <c>&lt;head&gt;</c> — meta tags in the body must not satisfy these checks.</summary>
    private static string Head()
    {
        var html = File.ReadAllText(Path.Combine(LoadWebRoot(), "index.html"));
        var end = html.IndexOf("</head>", StringComparison.Ordinal);
        Assert.True(end > 0, "index.html has no </head>");
        return html[..end];
    }

    private static string? FindTag(string head, string tagName, string attribute, string value) =>
        Regex.Matches(head, $@"<{tagName}\b[^>]*>")
            .Select(m => m.Value)
            .SingleOrDefault(tag => Regex.IsMatch(
                tag,
                $@"\b{attribute}\s*=\s*""{Regex.Escape(value)}""",
                RegexOptions.IgnoreCase));

    private static string Content(string head, string tagName, string attribute, string value)
    {
        var tag = FindTag(head, tagName, attribute, value);
        Assert.True(tag is not null, $"<{tagName} {attribute}=\"{value}\"> is missing from <head>");
        var content = Regex.Match(tag!, @"\bcontent\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
        Assert.True(content.Success, $"<{tagName} {attribute}=\"{value}\"> has no content attribute");
        return content.Groups[1].Value;
    }

    private static string LinkHref(string head, string rel)
    {
        var tag = FindTag(head, "link", "rel", rel);
        Assert.True(tag is not null, $"<link rel=\"{rel}\"> is missing from <head>");
        var href = Regex.Match(tag!, @"\bhref\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
        Assert.True(href.Success, $"<link rel=\"{rel}\"> has no href attribute");
        return href.Groups[1].Value;
    }

    private static string Title(string head)
    {
        var match = Regex.Match(head, "<title>([^<]*)</title>", RegexOptions.IgnoreCase);
        Assert.True(match.Success, "index.html <head> has no <title>");
        return match.Groups[1].Value.Trim();
    }

    private static (int Width, int Height) PngSize(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length >= 33, $"{path} is too short to be a PNG (likely the SPA HTML fallback)");
        Assert.Equal(
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
            bytes[..8]);
        // PNG layout: 8-byte signature, then the IHDR chunk: 4-byte length, "IHDR",
        // 4-byte big-endian width, 4-byte big-endian height.
        Assert.Equal("IHDR", Encoding.ASCII.GetString(bytes, 12, 4));
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        return (width, height);
    }

    [Fact]
    public void HtmlElement_DeclaresSpanishArgentinaLocale()
    {
        var html = File.ReadAllText(Path.Combine(LoadWebRoot(), "index.html"));
        Assert.Matches(
            new Regex(@"<html\b[^>]*\blang=""es-AR""", RegexOptions.IgnoreCase),
            html);
    }

    [Fact]
    public void Head_DeclaresOneAbsoluteCanonicalOnTheApex()
    {
        var head = Head();
        var canonical = LinkHref(head, "canonical");

        Assert.True(
            canonical.StartsWith(Apex + "/", StringComparison.Ordinal),
            $"canonical must be an absolute {Apex} URL, got '{canonical}'");
        Assert.True(Uri.TryCreate(canonical, UriKind.Absolute, out var uri));
        Assert.Equal("https", uri!.Scheme);
        Assert.Equal("arggonstores.com", uri.Host);

        // Exactly one canonical tag: a second one is ignored by crawlers and hides drift.
        Assert.Single(Regex.Matches(head, @"<link\b[^>]*\brel=""canonical""", RegexOptions.IgnoreCase));

        var ogUrl = Content(head, "meta", "property", "og:url");
        Assert.Equal(canonical, ogUrl);
    }

    [Fact]
    public void Head_DeclaresSocialImageWithDimensionsSiteNameAndLocale()
    {
        var head = Head();

        var ogImage = Content(head, "meta", "property", "og:image");
        Assert.True(
            ogImage.StartsWith(Apex + "/", StringComparison.Ordinal),
            $"og:image must be an absolute {Apex} URL, got '{ogImage}'");
        Assert.EndsWith("/og-image.png", ogImage, StringComparison.Ordinal);

        Assert.Equal("1200", Content(head, "meta", "property", "og:image:width"));
        Assert.Equal("630", Content(head, "meta", "property", "og:image:height"));
        Assert.Equal("ArggonStores", Content(head, "meta", "property", "og:site_name"));
        Assert.Equal("es_AR", Content(head, "meta", "property", "og:locale"));
        Assert.Equal("summary_large_image", Content(head, "meta", "name", "twitter:card"));
        Assert.Equal(ogImage, Content(head, "meta", "name", "twitter:image"));
    }

    [Fact]
    public void Head_DescribesTheStorefrontNotThePos()
    {
        var head = Head();
        var title = Title(head);
        var description = Content(head, "meta", "name", "description");

        Assert.Contains("ArggonStores", title, StringComparison.Ordinal);
        Assert.DoesNotContain("POS", title, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Punto de Venta", description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("tiendas", description, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(title, Content(head, "meta", "property", "og:title"));
        Assert.Equal(description, Content(head, "meta", "property", "og:description"));
    }

    [Fact]
    public void OgImage_IsARealPngAtTheAdvertisedDimensions()
    {
        var path = Path.Combine(LoadWebRoot(), "og-image.png");
        Assert.True(File.Exists(path), "wwwroot/og-image.png is missing (social unfurls would show no image)");
        Assert.Equal((1200, 630), PngSize(path));
    }
}
