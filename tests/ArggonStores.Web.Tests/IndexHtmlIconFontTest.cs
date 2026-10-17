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

        Assert.Contains(
            "<link rel=\"preload\" href=\"fonts/material-symbols-outlined.woff2\" as=\"font\" type=\"font/woff2\" crossorigin",
            head);
        Assert.Contains("<script src=\"js/iconFont.js\"></script>", head);
        Assert.True(File.Exists(Path.Combine(root, "js", "iconFont.js")));
        Assert.True(File.Exists(Path.Combine(root, "fonts", "material-symbols-outlined.woff2")));
    }

    [Fact]
    public void CompiledCss_HidesIconsUntilFontReady()
    {
        var css = File.ReadAllText(Path.Combine(WebRoot(), "css", "app.css"));
        Assert.Contains("html:not(.icons-ready) .material-symbols-outlined{visibility:hidden", css);
    }
}
