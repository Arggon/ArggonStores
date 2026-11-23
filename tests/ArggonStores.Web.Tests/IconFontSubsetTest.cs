using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;








public class IconFontSubsetTest
{
    private static readonly Regex IconElementText = new(
        "class=\"[^\"]*\\bmaterial-symbols-outlined\\b[^\"]*\"[^>]*>([^<]*)<",
        RegexOptions.Compiled | RegexOptions.Singleline);




    private static readonly Regex StringLiteral = new("\"([a-z0-9_]+)\"", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string WebProject() => Path.Combine(RepoRoot(), "src", "blazor", "ArggonStores.Web");

    private static HashSet<string> ReadNames(string path) =>
        File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToHashSet(StringComparer.Ordinal);

    private static Dictionary<string, string> ReadLock() =>
        File.ReadAllLines(Path.Combine(WebProject(), "IconFont", "subset.lock"))
            .Where(l => l.Contains('=') && !l.StartsWith('#'))
            .Select(l => l.Split('=', 2))
            .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.Ordinal);

    private static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();



    private static IEnumerable<string> SourceFiles()
    {
        var skip = new[] { "bin", "obj", "node_modules", "lib", "_framework" };
        var exts = new[] { ".razor", ".cs", ".html", ".js" };
        return Directory.EnumerateFiles(WebProject(), "*.*", SearchOption.AllDirectories)
            .Where(f => exts.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.EndsWith(".min.js", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(skip.Contains));
    }

    [Fact]
    public void EveryIconNameUsedInCode_IsInTheSubsetList()
    {
        var all = ReadNames(Path.Combine(WebProject(), "IconFont", "all-icon-names.txt"));
        var subset = ReadNames(Path.Combine(WebProject(), "IconFont", "icon-names.txt"));
        Assert.True(all.Count > 4000, "all-icon-names.txt should list the full font's ligatures");

        var used = new SortedSet<string>(StringComparer.Ordinal);
        var nonIcons = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles())
        {
            var text = File.ReadAllText(file);
            foreach (var m in IconElementText.Matches(text).Cast<System.Text.RegularExpressions.Match>())
            {
                var name = m.Groups[1].Value.Trim();
                if (Regex.IsMatch(name, "^[a-z0-9_]+$"))
                {
                    if (all.Contains(name)) used.Add(name);
                    else nonIcons.Add($"{name} ({Path.GetFileName(file)})");
                }
            }

            foreach (var m in StringLiteral.Matches(text).Cast<System.Text.RegularExpressions.Match>())
            {
                if (all.Contains(m.Groups[1].Value)) used.Add(m.Groups[1].Value);
            }
        }

        Assert.True(used.Count > 50, $"the scan found only {used.Count} icon names; is it reading src/blazor/ArggonStores.Web?");
        Assert.True(nonIcons.Count == 0,
            "these icon elements contain text that is not a Material Symbols name: " + string.Join(", ", nonIcons));
        var missing = used.Where(n => !subset.Contains(n)).ToList();
        Assert.True(missing.Count == 0,
            "icon names used in code but missing from IconFont/icon-names.txt (they would render as words): "
            + string.Join(", ", missing) + ". Add them and run scripts/subset-icon-font.sh.");
    }

    [Fact]
    public void SubsetList_OnlyHasRealIconNames()
    {
        var all = ReadNames(Path.Combine(WebProject(), "IconFont", "all-icon-names.txt"));
        var unknown = ReadNames(Path.Combine(WebProject(), "IconFont", "icon-names.txt")).Where(n => !all.Contains(n)).ToList();
        Assert.True(unknown.Count == 0, "not Material Symbols names: " + string.Join(", ", unknown));
    }

    [Fact]
    public void CommittedFont_WasGeneratedFromTheCurrentList()
    {
        var web = WebProject();
        var lockFile = ReadLock();
        var names = File.ReadAllText(Path.Combine(web, "IconFont", "icon-names.txt")).Replace("\r\n", "\n");
        Assert.True(Sha256Hex(Encoding.UTF8.GetBytes(names)) == lockFile["names_sha256"],
            "IconFont/icon-names.txt changed since the font was generated: run scripts/subset-icon-font.sh");

        var font = File.ReadAllBytes(Path.Combine(web, "wwwroot", "fonts", "material-symbols-outlined.woff2"));
        var fontSha = Sha256Hex(font);
        Assert.Equal(lockFile["font_sha256"], fontSha);
        Assert.True(font.Length < 64 * 1024, $"the icon font should be a small subset, not {font.Length} bytes");


        var versioned = $"fonts/material-symbols-outlined.woff2?v={fontSha[..8]}";
        Assert.Contains(versioned, File.ReadAllText(Path.Combine(web, "wwwroot", "index.html")));
        Assert.Contains(versioned, File.ReadAllText(Path.Combine(web, "Styles", "app.css")));
        Assert.Contains(versioned, File.ReadAllText(Path.Combine(web, "wwwroot", "css", "app.css")));
    }

    [Fact]
    public void FullFont_IsNotShippedInWwwroot()
    {
        var fonts = Directory.GetFiles(Path.Combine(WebProject(), "wwwroot"), "*.woff2", SearchOption.AllDirectories);
        Assert.All(fonts, f => Assert.True(new FileInfo(f).Length < 200 * 1024, $"{f} is too large to ship"));
    }
}
