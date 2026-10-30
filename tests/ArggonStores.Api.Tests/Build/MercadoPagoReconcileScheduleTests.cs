using System.Text.Json;

namespace ArggonStores.Tests.Build;

/// <summary>#748c: schedule/config wiring stays disabled until Gonzalo OK; meter is exported.</summary>
public class MercadoPagoReconcileScheduleTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Theory]
    [InlineData("src/api/ArggonStores.Api/appsettings.json")]
    [InlineData("src/api/ArggonStores.Api/appsettings.Development.json")]
    [InlineData("src/api/ArggonStores.Api/appsettings.Testing.json")]
    public void Appsettings_ReconcileEnabled_IsFalse(string relativePath)
    {
        var path = Path.Combine(RepoRoot, relativePath);
        Assert.True(File.Exists(path), path);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.True(doc.RootElement.TryGetProperty("Reconcile", out var reconcile), relativePath);
        Assert.True(reconcile.TryGetProperty("Enabled", out var enabled), relativePath);
        Assert.False(enabled.GetBoolean(), $"{relativePath} must keep Reconcile:Enabled=false");
        Assert.Equal(15, reconcile.GetProperty("PeriodMinutes").GetInt32());
    }

    [Fact]
    public void AppHost_Pins_ReconcileEnabledFalse_AndPeriod()
    {
        var path = Path.Combine(RepoRoot, "aspire/ArggonStores.AppHost/Program.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("""WithEnvironment("Reconcile__Enabled", "false")""", text, StringComparison.Ordinal);
        Assert.Contains("""WithEnvironment("Reconcile__PeriodMinutes", "15")""", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ServiceDefaults_Exports_ReconcileMeter()
    {
        var path = Path.Combine(RepoRoot, "aspire/ArggonStores.ServiceDefaults/Extensions.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("""AddMeter("ArggonStores.MercadoPago.Reconcile")""", text, StringComparison.Ordinal);
        Assert.Contains("AddOtlpExporter", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HostedService_Emits_CandidatesReconciledFailed_Metrics()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("mp.reconcile.candidates_found", text, StringComparison.Ordinal);
        Assert.Contains("mp.reconcile.reconciled", text, StringComparison.Ordinal);
        Assert.Contains("mp.reconcile.failed", text, StringComparison.Ordinal);
        Assert.Contains("mp.reconcile.pending_eligible_gauge", text, StringComparison.Ordinal);
        Assert.Contains("mp.reconcile.last_sweep_unix", text, StringComparison.Ordinal);
    }

    [Fact]
    public void MonitoringIaC_And_Runbook_Exist()
    {
        Assert.True(File.Exists(Path.Combine(RepoRoot, "infra/monitoring/mp-reconcile-alerts.bicep")));
        Assert.True(File.Exists(Path.Combine(RepoRoot, "infra/monitoring/README.md")));
        Assert.True(File.Exists(Path.Combine(RepoRoot, "ArggonManager/docs/runbooks/mp-order-reconcile.md")));
        Assert.True(File.Exists(Path.Combine(RepoRoot, "docs/runbooks/mp-order-reconcile.md")));
    }
}
