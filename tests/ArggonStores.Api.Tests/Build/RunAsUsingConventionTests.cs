using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Build;

/// <summary>
/// ADR-0008 / #1006: every <c>RunAs(</c> / <c>RunAsPlatform(</c> under <c>src/</c>
/// must be disposed (via <c>using</c> / <c>using var</c>, or
/// <c>Response.RegisterForDispose</c> for request-lifetime middleware scopes).
/// </summary>
public class RunAsUsingConventionTests
{
    private static readonly Regex CallSite = new(
        @"\.(RunAs|RunAsPlatform)\s*\(",
        RegexOptions.Compiled);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void RunAs_And_RunAsPlatform_CallSites_AreDisposed()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");
        Assert.True(Directory.Exists(srcRoot), $"src/ not found under {RepoRoot}");

        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            // ITenantContext interface declarations are not call sites.
            if (file.EndsWith("ITenantContext.cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!CallSite.IsMatch(lines[i]))
                {
                    continue;
                }

                // Skip interface / abstract method signatures.
                var trimmed = lines[i].TrimStart();
                if (trimmed.StartsWith("IDisposable ", StringComparison.Ordinal)
                    || trimmed.Contains("IDisposable RunAs", StringComparison.Ordinal)
                    || trimmed.Contains("IDisposable RunAsPlatform", StringComparison.Ordinal))
                {
                    continue;
                }

                var windowStart = Math.Max(0, i - 4);
                var window = string.Join('\n', lines[windowStart..(i + 1)]);
                var disposed =
                    window.Contains("using ", StringComparison.Ordinal)
                    || window.Contains("RegisterForDispose", StringComparison.Ordinal);

                if (!disposed)
                {
                    offenders.Add($"{relative}:{i + 1}: {trimmed}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "RunAs/RunAsPlatform must be disposed (using / using var / RegisterForDispose):\n  - " +
            string.Join("\n  - ", offenders));
    }
}
