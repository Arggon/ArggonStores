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

    [Fact]
    public void MonitoringIaC_DerivesWindowsFromPeriodMinutes_AndHasDoubleChargeAlert()
    {
        // #1089 P3: no hard-coded PT15M/PT30M on heartbeat; DoubleCharge rule present.
        var text = File.ReadAllText(Path.Combine(RepoRoot, "infra/monitoring/mp-reconcile-alerts.bicep"));
        Assert.Contains("param periodMinutes int = 15", text, StringComparison.Ordinal);
        Assert.Contains("var evaluationFrequencyIso", text, StringComparison.Ordinal);
        Assert.Contains("var heartbeatWindowIso", text, StringComparison.Ordinal);
        Assert.Contains("mp-reconcile-double-charge", text, StringComparison.Ordinal);
        Assert.Contains("raised DoubleCharge", text, StringComparison.Ordinal);
        Assert.Contains("enableDoubleChargeAlert", text, StringComparison.Ordinal);
        // Heartbeat must use derived vars, not literal PT15M/PT30M property assignments.
        Assert.Contains("evaluationFrequency: evaluationFrequencyIso", text, StringComparison.Ordinal);
        Assert.Contains("windowSize: heartbeatWindowIso", text, StringComparison.Ordinal);
        Assert.DoesNotContain("evaluationFrequency: 'PT15M'", text, StringComparison.Ordinal);
        Assert.DoesNotContain("windowSize: 'PT30M'", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HostedService_UsesAdvisorySweepLock()
    {
        var service = File.ReadAllText(Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs"));
        var lockFile = File.ReadAllText(Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/MercadoPagoReconcileSweepLock.cs"));
        Assert.Contains("IMercadoPagoReconcileSweepLock", service, StringComparison.Ordinal);
        Assert.Contains("TryAcquireAsync", service, StringComparison.Ordinal);
        Assert.Contains("another replica holds the advisory lease", service, StringComparison.Ordinal);
        Assert.Contains("pg_try_advisory_lock", lockFile, StringComparison.Ordinal);
        Assert.Contains("748_1089L", lockFile, StringComparison.Ordinal);
        Assert.Contains("pg_advisory_unlock", lockFile, StringComparison.Ordinal);
        Assert.Contains("Pooling = false", lockFile, StringComparison.Ordinal);
        Assert.Contains("Multiplexing = false", lockFile, StringComparison.Ordinal);
        Assert.Contains("autoMitigate: true", File.ReadAllText(Path.Combine(RepoRoot, "infra/monitoring/mp-reconcile-alerts.bicep")), StringComparison.Ordinal);
        Assert.Contains("format(", File.ReadAllText(Path.Combine(RepoRoot, "infra/monitoring/mp-reconcile-alerts.bicep")), StringComparison.Ordinal);
        Assert.DoesNotContain("RaisedReason=DoubleCharge", File.ReadAllText(Path.Combine(RepoRoot, "infra/monitoring/mp-reconcile-alerts.bicep")), StringComparison.Ordinal);
    }
}
