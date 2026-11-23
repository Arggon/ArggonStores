using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;












public class IndexHtmlScriptTagsTest
{
    private static readonly Regex ScriptTagRegex = new(
        """<script\b[^>]*\bsrc="([^"]+)"[^>]*>\s*</script>""",
        RegexOptions.Compiled);

    private static readonly Regex UsesEsmExportRegex = new(
        """^export\s""",
        RegexOptions.Compiled | RegexOptions.Multiline);




    private static readonly Regex ModuleTypeRegex = new(
        "\\btype=\"module\"",
        RegexOptions.Compiled);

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
    public void StaticallyListedJsScripts_UsingEsmExports_LoadAsModules()
    {
        var webRoot = LoadWebRoot();
        var indexHtml = File.ReadAllText(Path.Combine(webRoot, "index.html"));

        var tags = ScriptTagRegex.Matches(indexHtml)
            .Select(m => (Src: m.Groups[1].Value, Attributes: m.Value))
            .Where(t => t.Src.StartsWith("js/", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(tags);

        foreach (var (src, attributes) in tags)
        {

            var pathPart = src.Split('?', 2)[0].Split('#', 2)[0];
            var jsPath = Path.Combine(webRoot, pathPart.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(jsPath), $"index.html references missing file {src}");

            if (UsesEsmExportRegex.IsMatch(File.ReadAllText(jsPath)))
            {
                Assert.True(
                    ModuleTypeRegex.IsMatch(attributes),
                    $"{src} uses ES module exports but is loaded as a classic script " +
                    "(no type=\"module\") — it throws SyntaxError: Unexpected token 'export' " +
                    "on every page and never loads (bug-receipt-print-classic-script-exports).");
            }
        }
    }

    [Fact]
    public void ReceiptPrintScript_LoadsAsEsModule()
    {
        var webRoot = LoadWebRoot();
        var indexHtml = File.ReadAllText(Path.Combine(webRoot, "index.html"));

        var tag = ScriptTagRegex.Matches(indexHtml)
            .FirstOrDefault(m => m.Groups[1].Value == "js/receipt-print.js");
        Assert.True(
            tag is not null,
            "index.html must statically list js/receipt-print.js (POS receipt printing warm-up)");

        var jsPath = Path.Combine(webRoot, "js", "receipt-print.js");
        Assert.True(
            UsesEsmExportRegex.IsMatch(File.ReadAllText(jsPath)),
            "receipt-print.js is expected to keep ES module exports — ReceiptPrintService " +
            "consumes it via dynamic import()");

        Assert.True(
            ModuleTypeRegex.IsMatch(tag!.Value),
            "js/receipt-print.js must be loaded with type=\"module\": its exports are " +
            "invalid in a classic script (SyntaxError on every page, thermal receipt " +
            "printing broken — bug-receipt-print-classic-script-exports)");
    }

    [Fact]
    public void ModalDialogScript_LoadsAtStartupAsEsModule()
    {




        var webRoot = LoadWebRoot();
        var indexHtml = File.ReadAllText(Path.Combine(webRoot, "index.html"));

        var tag = ScriptTagRegex.Matches(indexHtml)
            .FirstOrDefault(m => m.Groups[1].Value == "js/modalDialog.js");

        Assert.True(
            tag is not null,
            "index.html must statically list js/modalDialog.js (dialog focus history from startup)");
        Assert.True(
            ModuleTypeRegex.IsMatch(tag!.Value),
            "js/modalDialog.js must be loaded with type=\"module\" (its exports are invalid in a classic script)");
    }
}
