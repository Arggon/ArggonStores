namespace ArggonStores.Web.Tests;








public class IndexHtmlIconFontTest
{
    private static string WebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot");
    }

    [Fact]
    public void IndexHtml_PreloadsIconFont_AndLoadsGateScriptInHead()
    {
        var root = WebRoot();
        var html = File.ReadAllText(Path.Combine(root, "index.html"));
        var head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];

        Assert.Contains("rel=\"preload\"", head);
        Assert.Contains("fonts/material-symbols-outlined.woff2", head);
        Assert.Contains("as=\"font\"", head);
        Assert.Contains("type=\"font/woff2\"", head);
        Assert.Contains("crossorigin", head);

        var scriptLine = head.Split('\n').FirstOrDefault(l => l.Contains("iconFont.js", StringComparison.Ordinal));
        Assert.False(string.IsNullOrWhiteSpace(scriptLine), "expected iconFont.js script tag in <head>");
        Assert.Contains("js/iconFont.js", scriptLine!);
        Assert.Contains("?v=20261016b", scriptLine);
        Assert.Contains("defer", scriptLine);

        Assert.True(File.Exists(Path.Combine(root, "js", "iconFont.js")));
        Assert.True(File.Exists(Path.Combine(root, "fonts", "material-symbols-outlined.woff2")));
    }

    [Fact]
    public void CompiledCss_HidesIconsUntilFontReady()
    {
        var css = File.ReadAllText(Path.Combine(WebRoot(), "css", "app.css"));
        Assert.Contains("html:not(.icons-ready)", css);
        Assert.Contains(".material-symbols-outlined", css);
        Assert.Contains("visibility:hidden", css);
    }

    [Fact]
    public void CompiledCss_RevealsIconsWithoutJs_AfterAFewSeconds()
    {


        var css = File.ReadAllText(Path.Combine(WebRoot(), "css", "app.css"));
        Assert.Contains("@keyframes icons-reveal", css);
        Assert.Contains("visibility:visible", css);
        var rule = System.Text.RegularExpressions.Regex.Match(css, @"html:not\(\.icons-ready\) \.material-symbols-outlined\{([^}]*)\}");
        Assert.True(rule.Success, "expected the icons-ready hiding rule");
        Assert.Contains("icons-reveal", rule.Groups[1].Value);
        Assert.Matches(@"\b0s\b.*\b[1-9]s\b", rule.Groups[1].Value);
        Assert.DoesNotContain("visibility:hidden", rule.Groups[1].Value);
    }
}
