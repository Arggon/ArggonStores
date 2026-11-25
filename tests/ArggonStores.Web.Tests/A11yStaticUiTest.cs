using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

public class A11yStaticUiTest
{
    private static string LoadWeb()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web");
        Assert.True(Directory.Exists(path), $"web project not found at {path}");
        return path;
    }

    private static string ElementById(string html, string id)
    {
        var match = Regex.Match(
            html,
            $@"<(?<tag>[a-z][a-z0-9]*)\b[^>]*\bid=""{Regex.Escape(id)}""[^>]*>",
            RegexOptions.IgnoreCase);
        Assert.True(match.Success, $"#{id} is missing from index.html");
        return match.Value;
    }

    [Fact]
    public void LoadingScreen_IsAPoliteStatusRegion()
    {
        var html = File.ReadAllText(Path.Combine(LoadWeb(), "wwwroot", "index.html"));

        var loading = ElementById(html, "loading-screen");

        Assert.Contains("role=\"status\"", loading);
        Assert.Contains("aria-live=\"polite\"", loading);
    }

    [Fact]
    public void BlazorErrorUi_IsASpanishAlert_AndKeepsTheReloadLink()
    {
        var html = File.ReadAllText(Path.Combine(LoadWeb(), "wwwroot", "index.html"));

        var errorUi = ElementById(html, "blazor-error-ui");

        Assert.Contains("role=\"alert\"", errorUi);
        Assert.DoesNotContain("An unhandled error has occurred", html, StringComparison.Ordinal);
        Assert.Contains("No se pudo cargar la aplicación.", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\".\"", html, StringComparison.Ordinal);
        Assert.Contains(">Recargar</a>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void SkipLinkStyles_HideUntilFocused_AndUseDesignTokens()
    {
        var css = File.ReadAllText(Path.Combine(LoadWeb(), "Styles", "app.css"));

        var hidden = Regex.Match(
            css,
            @"\.visually-hidden:where\(:not\(:focus-within,\s*:active\)\)\s*\{(?<body>[^}]+)\}");
        Assert.True(hidden.Success, "the shared visually-hidden rule is missing from Styles/app.css");
        Assert.Contains("clip-path: inset(50%)", hidden.Groups["body"].Value);

        var visible = Regex.Match(css, @"\.skip-link\s*\{(?<body>[^}]+)\}");
        Assert.True(visible.Success, "the .skip-link rule is missing from Styles/app.css");
        var body = visible.Groups["body"].Value;
        Assert.Contains("position: fixed", body);
        Assert.Contains("top: 0", body);
        Assert.Contains("left: 0", body);
        Assert.Contains("var(--color-surface-container-lowest)", body);
        Assert.Contains("var(--color-on-surface)", body);
    }

    [Fact]
    public void BuiltCssBundle_ContainsTheSkipLinkRules()
    {
        var bundle = File.ReadAllText(Path.Combine(LoadWeb(), "wwwroot", "css", "app.css"));

        Assert.Contains(".skip-link{", bundle, StringComparison.Ordinal);
        Assert.Contains(".skip-link:focus-visible{", bundle, StringComparison.Ordinal);
        Assert.Contains(".visually-hidden:where(:not(:focus-within,:active)){", bundle, StringComparison.Ordinal);
    }
}
