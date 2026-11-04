namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>
/// Security #1175 P3 #2 / ADR-0008: pin the overdue sweep platform reason to
/// <c>ConstanciaOverdueService</c> only (file-level allowlist is not enough).
/// </summary>
public class ConstanciaOverdueArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private const string SweepReason = "constancia-overdue-72h-sweep";

    [Fact]
    public void HostedService_PlatformReason_IsAllowlistedConstant()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/ConstanciaOverdueService.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.Contains("RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason)", text, StringComparison.Ordinal);
        Assert.Contains(SweepReason, File.ReadAllText(Path.Combine(
            RepoRoot,
            "src/api/ArggonStores.Application/Billing/Constancia/ConstanciaOverdueTracker.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void SweepReason_AppearsOnlyInConstanciaOverdueService_UnderSrc()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");
        Assert.True(Directory.Exists(srcRoot), srcRoot);

        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (!text.Contains(SweepReason, StringComparison.Ordinal))
                continue;

            var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            // Constant definition lives on the tracker; the only RunAsPlatform call site is the hosted service.
            if (relative is
                "src/api/ArggonStores.Application/Billing/Constancia/ConstanciaOverdueTracker.cs"
                or "src/api/ArggonStores.Api/Services/ConstanciaOverdueService.cs")
            {
                continue;
            }

            hits.Add(relative);
        }

        Assert.True(
            hits.Count == 0,
            "constancia-overdue-72h-sweep must only appear on ConstanciaOverdueTracker (definition) " +
            "and ConstanciaOverdueService (RunAsPlatform call). Offenders:\n  - " +
            string.Join("\n  - ", hits));
    }

    [Fact]
    public void Allowlist_IncludesConstanciaOverdueService()
    {
        var path = Path.Combine(RepoRoot, "tests/ArggonStores.Api.Tests/Build/RunAsPlatformAllowlistTests.cs");
        var text = File.ReadAllText(path);
        Assert.Contains(
            "src/api/ArggonStores.Api/Services/ConstanciaOverdueService.cs",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Tracker_DoesNotCall_RunAsPlatform()
    {
        var path = Path.Combine(
            RepoRoot,
            "src/api/ArggonStores.Application/Billing/Constancia/ConstanciaOverdueTracker.cs");
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("RunAsPlatform(", text, StringComparison.Ordinal);
    }
}
