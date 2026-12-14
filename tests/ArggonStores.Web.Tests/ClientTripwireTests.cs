using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

public class ClientTripwireTests
{
    private static readonly Regex CSharpString = new(
        """
        "((?:[^"\\]|\\.)*)"
        """,
        RegexOptions.Compiled);

    private static readonly Regex ModulePath = new(
        """^(?:\.{1,2}/|/)*(js/[A-Za-z0-9][A-Za-z0-9_.-]*\.js)$""",
        RegexOptions.Compiled);

    private static readonly Regex PageDirective = new(
        """
        @page\s+"([^"]+)"
        """,
        RegexOptions.Compiled);

    private static readonly Regex HrefAttribute = new(
        """
        href="([^"]*)"
        """,
        RegexOptions.Compiled);

    private static readonly Regex MenuTarget = new(
        """
        To\s*=\s*"([^"]*)"
        """,
        RegexOptions.Compiled);

    private static readonly Regex NavigateToLiteral = new(
        """
        NavigateTo\(\s*"((?:[^"\\]|\\.)*)"
        """,
        RegexOptions.Compiled);

    private static readonly Regex SchemePrefix = new(
        """^[A-Za-z][A-Za-z0-9+.-]*:""",
        RegexOptions.Compiled);

    private static readonly Regex RouteParameter = new(
        """^\{[^{}]*\}$""",
        RegexOptions.Compiled);

    private static readonly Dictionary<string, string> UnresolvedRoutes = new(StringComparer.Ordinal);

    [Fact]
    public void EverySpelledJsModulePath_HasAFileUnderWwwroot()
    {
        var web = WebProject();
        var wwwRoot = Path.Combine(web, "wwwroot");
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var found = 0;
        foreach (var file in SourceFiles(web, ".cs", ".razor"))
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match literal in CSharpString.Matches(text))
            {
                var path = ModulePath.Match(literal.Groups[1].Value);
                if (!path.Success) continue;
                found++;
                var resolved = NormalizeModulePath(path.Groups[1].Value);
                var underWwwRoot = resolved is not null && File.Exists(Path.Combine(wwwRoot, resolved));
                if (!underWwwRoot)
                    missing.Add($"{Site(web, file, literal.Index, text)}: '{literal.Groups[1].Value}' does not resolve to a file under wwwroot");
            }
        }

        Assert.True(found >= 15, $"the scan found only {found} js module references; is it reading src/blazor/ArggonStores.Web?");
        Assert.True(missing.Count == 0, "js module paths with no file: " + string.Join("; ", missing));
    }

    [Fact]
    public void EverySpelledRouteLiteral_MatchesAPageRoute()
    {
        var web = WebProject();
        var templates = new List<string[]>();
        foreach (var file in SourceFiles(web, ".razor"))
        {
            var text = File.ReadAllText(file);
            templates.AddRange(PageDirective.Matches(text).Select(m => Segments(m.Groups[1].Value)));
        }

        Assert.True(templates.Count >= 30, $"the scan found only {templates.Count} @page routes; is it reading src/blazor/ArggonStores.Web?");

        var literals = new List<(string At, string Route)>();
        foreach (var file in SourceFiles(web, ".cs", ".razor"))
        {
            var text = File.ReadAllText(file);
            if (file.EndsWith(".razor", StringComparison.Ordinal))
                literals.AddRange(Collect(HrefAttribute, web, file, text));
            if (file.EndsWith("ManagerLayout.razor", StringComparison.Ordinal))
                literals.AddRange(Collect(MenuTarget, web, file, text));
            literals.AddRange(Collect(NavigateToLiteral, web, file, text));
        }

        Assert.True(literals.Count >= 60, $"the scan found only {literals.Count} route literals; is it reading src/blazor/ArggonStores.Web?");

        var broken = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (at, route) in literals)
        {
            if (UnresolvedRoutes.ContainsKey(route) || IsNotARouteReference(route)) continue;
            var target = Segments(route);
            if (!templates.Any(t => MatchesTemplate(t, target)))
                broken.Add($"{at}: '{route}' matches no @page route");
        }

        Assert.True(broken.Count == 0, "route literals with no page: " + string.Join("; ", broken));
    }

    private static string WebProject()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web");
    }

    private static IEnumerable<string> SourceFiles(string web, params string[] extensions)
    {
        var skip = new[] { "bin", "obj", "node_modules" };
        return Directory.EnumerateFiles(web, "*.*", SearchOption.AllDirectories)
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(skip.Contains));
    }

    private static IEnumerable<(string At, string Route)> Collect(Regex pattern, string web, string file, string text) =>
        pattern.Matches(text)
            .Select(m => (At: Site(web, file, m.Groups[1].Index, text), Route: m.Groups[1].Value));

    private static bool IsNotARouteReference(string route) =>
        route.Length == 0
        || route.StartsWith('#')
        || route.StartsWith('?')
        || route.Contains('@')
        || route.Contains('{')
        || route.StartsWith("//", StringComparison.Ordinal)
        || SchemePrefix.IsMatch(route);

    private static string? NormalizeModulePath(string raw)
    {
        var parts = new List<string>();
        foreach (var part in raw.Split('/'))
        {
            if (part is "." or "") continue;
            if (part == "..")
            {
                if (parts.Count == 0) return null;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return string.Join('/', parts);
    }

    private static string[] Segments(string route) =>
        route.Split('?', 2)[0].TrimEnd('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static bool MatchesTemplate(string[] template, string[] target)
    {
        if (template.Length != target.Length) return false;
        for (var i = 0; i < template.Length; i++)
        {
            if (!RouteParameter.IsMatch(template[i]) && template[i] != target[i]) return false;
        }

        return true;
    }

    private static string Site(string web, string file, int index, string text) =>
        $"{Path.GetRelativePath(web, file).Replace('\\', '/')}:{text.AsSpan(0, index).Count('\n') + 1}";
}
