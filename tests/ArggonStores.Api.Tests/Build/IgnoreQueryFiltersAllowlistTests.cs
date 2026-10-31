using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Build;

/// <summary>
/// ADR-0008 / #1006 S2: every <c>IgnoreQueryFilters(</c> call site under <c>src/</c>
/// must be on this allowlist. S2 uses <c>RunAsPlatform</c> / <c>IsPlatform</c> for
/// cross-store reads; the allowlist starts empty and grows only after Architect/Security review.
/// </summary>
public class IgnoreQueryFiltersAllowlistTests
{
    // Relative to repo root, forward slashes. Keep sorted.
    private static readonly string[] AllowedRelativePaths = [];

    private static readonly Regex CallSite = new(
        @"\.IgnoreQueryFilters\s*\(",
        RegexOptions.Compiled);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void IgnoreQueryFilters_CallSites_AreAllowlisted()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");
        Assert.True(Directory.Exists(srcRoot), $"src/ not found under {RepoRoot}");

        var offenders = new List<string>();
        var allowed = new HashSet<string>(AllowedRelativePaths, StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            var text = File.ReadAllText(file);
            if (!CallSite.IsMatch(text))
            {
                continue;
            }

            if (!allowed.Contains(relative))
            {
                offenders.Add(relative);
            }
        }

        Assert.True(
            offenders.Count == 0,
            "IgnoreQueryFilters call sites must be allowlisted (ADR-0008 / #1006 S2). " +
            "Prefer RunAsPlatform/IsPlatform; add a path only after Architect/Security review:\n  - " +
            string.Join("\n  - ", offenders));
    }

    [Fact]
    public void Allowlist_Entries_ExistOnDisk()
    {
        foreach (var relative in AllowedRelativePaths)
        {
            var full = Path.Combine(RepoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Allowlist entry missing on disk: {relative}");
        }
    }
}
