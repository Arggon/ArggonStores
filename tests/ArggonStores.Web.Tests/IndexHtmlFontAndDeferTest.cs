using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

public class IndexHtmlFontAndDeferTest
{
    private static readonly Regex LinkTagRegex = new(
        """<link\b[^>]*>""",
        RegexOptions.Compiled);

    private static readonly Regex ScriptTagRegex = new(
        """<script\b[^>]*\bsrc="([^"]+)"[^>]*>\s*</script>""",
        RegexOptions.Compiled);

    private static string WebRoot()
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

    private static string ReadIndexHtml() => File.ReadAllText(Path.Combine(WebRoot(), "index.html"));

    [Fact]
    public void IndexHtml_PreloadsInterAndManropeLatinFonts()
    {
        var html = ReadIndexHtml();
        var head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];
        var preloads = LinkTagRegex.Matches(head)
            .Select(match => match.Value)
            .Where(tag => tag.Contains("rel=\"preload\"", StringComparison.Ordinal))
            .ToList();

        foreach (var font in new[] { "fonts/inter-latin.woff2", "fonts/manrope-latin.woff2" })
        {
            var matches = preloads
                .Where(tag => tag.Contains($"href=\"{font}\"", StringComparison.Ordinal))
                .ToList();
            var tag = Assert.Single(matches);
            Assert.Contains("as=\"font\"", tag);
            Assert.Contains("type=\"font/woff2\"", tag);
            Assert.Contains("crossorigin", tag);
            Assert.True(File.Exists(Path.Combine(WebRoot(), font)), $"preloaded font {font} is missing");
        }

        Assert.Contains(preloads, tag => tag.Contains("fonts/material-symbols-outlined.woff2?v=adced8e0", StringComparison.Ordinal));
    }

    [Fact]
    public void ClassicNonCriticalScripts_AreDeferred_BootAndCanonicalAreNot()
    {
        var html = ReadIndexHtml();
        var tags = ScriptTagRegex.Matches(html)
            .Select(match => (Src: match.Groups[1].Value, Tag: match.Value))
            .ToList();

        foreach (var src in new[] { "js/scrollHeader.js", "js/scrollReveal.js", "js/mercadopago.js" })
        {
            var matches = tags.Where(tag => tag.Src == src).ToList();
            var tag = Assert.Single(matches);
            Assert.Contains("defer", tag.Tag);
            Assert.DoesNotContain("type=\"module\"", tag.Tag);
        }

        var deferred = tags
            .Where(tag => tag.Tag.Contains("defer", StringComparison.Ordinal))
            .Select(tag => tag.Src)
            .OrderBy(src => src, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[] { "js/iconFont.js?v=20261016b", "js/mercadopago.js", "js/scrollHeader.js", "js/scrollReveal.js" },
            deferred);

        var canonical = Assert.Single(tags.Where(tag => tag.Src == "js/canonical-host.js").ToList());
        Assert.DoesNotContain("defer", canonical.Tag);
        Assert.True(
            html.IndexOf("js/canonical-host.js", StringComparison.Ordinal) < html.IndexOf("css/app.css", StringComparison.Ordinal),
            "canonical-host.js must run before the stylesheet and render");

        var boot = Assert.Single(tags.Where(tag => tag.Src == "_framework/blazor.webassembly.js").ToList());
        Assert.DoesNotContain("defer", boot.Tag);
        Assert.DoesNotContain("type=\"module\"", boot.Tag);

        foreach (var src in new[] { "js/receipt-print.js", "js/date-time.js", "js/modalDialog.js" })
        {
            var tag = Assert.Single(tags.Where(t => t.Src == src).ToList());
            Assert.Contains("type=\"module\"", tag.Tag);
            Assert.DoesNotContain("defer", tag.Tag);
        }
    }
}
