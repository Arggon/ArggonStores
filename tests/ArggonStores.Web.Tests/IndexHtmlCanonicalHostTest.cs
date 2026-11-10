using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

/// <summary>
/// #1267 B1 (canonical host redirect, docs/runbooks/public-origin.md): the committed
/// <c>index.html</c> ships the redirect OFF (empty switch meta, set to "on" only by the prod deploy
/// via <c>scripts/deploy/set-canonical-origin.sh</c> when PUBLIC_ORIGIN is set), and
/// <c>js/canonical-host.js</c> runs synchronously before every other script so the redirect
/// happens before Blazor boots and touches per-origin storage. Security ruling: the target and
/// the source host are hard-coded in the script; the meta is only a switch.
/// </summary>
public class IndexHtmlCanonicalHostTest
{
    private const string Placeholder = """<meta name="arggon-canonical-redirect" content="" />""";

    private static readonly Regex ScriptTagRegex = new(
        """<script\b[^>]*>""",
        RegexOptions.Compiled);

    private static string LoadWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot");
    }

    private static string IndexHtml() => File.ReadAllText(Path.Combine(LoadWebRoot(), "index.html"));

    [Fact]
    public void CommittedIndexHtml_ShipsTheRedirectOff_WithExactlyOnePlaceholder()
    {
        var html = IndexHtml();

        Assert.Single(Regex.Matches(html, Regex.Escape(Placeholder)));
        Assert.Single(Regex.Matches(html, "arggon-canonical-redirect"));
    }

    [Fact]
    public void CanonicalHostScript_IsTheFirstScript_ClassicAndSynchronous_AfterItsMeta()
    {
        var html = IndexHtml();
        var tags = ScriptTagRegex.Matches(html).Select(m => m.Value).ToList();

        Assert.NotEmpty(tags);
        var first = tags[0];
        Assert.Contains("""src="js/canonical-host.js""", first);
        Assert.DoesNotMatch(@"\b(defer|async)\b|type=""module""", first);

        var headEnd = html.IndexOf("</head>", StringComparison.Ordinal);
        var scriptAt = html.IndexOf("""<script src="js/canonical-host.js">""", StringComparison.Ordinal);
        Assert.InRange(scriptAt, 0, headEnd);
        Assert.True(html.IndexOf(Placeholder, StringComparison.Ordinal) < scriptAt, "meta must precede the script that reads it");
        Assert.True(scriptAt < html.IndexOf("_framework/blazor.webassembly.js", StringComparison.Ordinal));
    }

    [Fact]
    public void CanonicalHostScript_HardCodesTheTargetAndTheExactSwaHost_AndUsesTheMetaOnlyAsASwitch()
    {
        var js = File.ReadAllText(Path.Combine(LoadWebRoot(), "js", "canonical-host.js"));

        Assert.Contains("var SWA_DEFAULT_HOST = 'lively-rock-0b3899b0f.7.azurestaticapps.net';", js);
        Assert.Contains("var PUBLIC_ORIGIN = 'https://arggonstores.com';", js);
        Assert.Contains("window.location.hostname !== SWA_DEFAULT_HOST", js);
        Assert.Contains("window.location.replace(PUBLIC_ORIGIN + window.location.pathname + window.location.search + window.location.hash)", js);
        // The only value read from the page is the switch's presence; never a URL from the DOM.
        Assert.Single(Regex.Matches(js, @"getAttribute\("));
        Assert.Contains("!meta.getAttribute('content')", js);
        Assert.Single(Regex.Matches(js, @"location\.replace\("));
        Assert.DoesNotMatch(@"\b(fetch|XMLHttpRequest|eval|Function|document\.write|innerHTML|localStorage|sessionStorage|new URL)\b", js);
        Assert.DoesNotMatch(@"^export\s", js);
    }
}
