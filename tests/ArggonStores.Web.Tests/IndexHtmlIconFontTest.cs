namespace ArggonStores.Web.Tests;

/// <summary>
/// bug-manager-icons-render-as-ligature-text: Material Symbols draws icons via
/// ligatures, so until its ~4 MB font is ready every icon paints as its name
/// ("dashboard", "logout"). font-display: block only hides text ~3 s, so the
/// shell must preload the font and keep icons hidden until iconFont.js marks
/// the document <c>icons-ready</c>.
/// </summary>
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
        Assert.Contains("?v=20261016", scriptLine);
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
}
