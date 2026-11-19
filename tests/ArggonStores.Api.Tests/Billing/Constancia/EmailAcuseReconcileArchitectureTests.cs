namespace ArggonStores.Tests.Billing.Constancia;

public class EmailAcuseReconcileArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private const string SweepReason = "email-acuse-24h-reconcile";

    [Fact]
    public void HostedService_PlatformReason_IsAllowlistedConstant()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/EmailAcuseReconcileService.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.Contains("RunAsPlatform(EmailAcuseReconcileTracker.PlatformSweepReason)", text, StringComparison.Ordinal);
        Assert.Contains(SweepReason, File.ReadAllText(Path.Combine(
            RepoRoot,
            "src/api/ArggonStores.Application/Billing/Constancia/EmailAcuseReconcileTracker.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void Allowlist_IncludesEmailAcuseReconcileService()
    {
        var path = Path.Combine(RepoRoot, "tests/ArggonStores.Api.Tests/Build/RunAsPlatformAllowlistTests.cs");
        var text = File.ReadAllText(path);
        Assert.Contains(
            "src/api/ArggonStores.Api/Services/EmailAcuseReconcileService.cs",
            text,
            StringComparison.Ordinal);
    }
}
