using System.Text.Json;

namespace ArggonStores.Tests.Build;

/// <summary>
/// #1266 ops resolution wiring (<c>task-1266-needsreceptor-out-of-window-ops</c>): the new flag is
/// off in every committed appsettings, the parked-hook meter is exported, the worker emits the
/// visibility gauges, and the runbook exists.
/// </summary>
public class PlatformInvoiceOpsWiringTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Theory]
    [InlineData("src/api/ArggonStores.Api/appsettings.json")]
    [InlineData("src/api/ArggonStores.Api/appsettings.Development.json")]
    [InlineData("src/api/ArggonStores.Api/appsettings.Testing.json")]
    public void Billing_PlatformInvoiceOpsEnabled_IsFalseWhenPresent(string relativePath)
    {
        var path = Path.Combine(RepoRoot, relativePath);
        Assert.True(File.Exists(path), path);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("Billing", out var billing))
            return;
        if (!billing.TryGetProperty("PlatformInvoiceOpsEnabled", out var enabled))
            return;
        Assert.False(enabled.GetBoolean(), $"{relativePath} must not enable Billing:PlatformInvoiceOpsEnabled");
    }

    [Fact]
    public void AppSettings_KeepsOpsFlagExplicitlyOff()
    {
        var path = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "appsettings.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var billing = doc.RootElement.GetProperty("Billing");
        Assert.False(billing.GetProperty("PlatformInvoiceOpsEnabled").GetBoolean());
        Assert.False(billing.GetProperty("PlatformInvoicingEnabled").GetBoolean());
    }

    [Fact]
    public void ServiceDefaults_Exports_ParkedHooksMeter()
    {
        var path = Path.Combine(RepoRoot, "aspire", "ArggonStores.ServiceDefaults", "Extensions.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("AddMeter(PlatformInvoiceOpsMeters.Name)", text, StringComparison.Ordinal);
        Assert.Equal("ArggonStores.Billing.PlatformInvoiceOps",
            ArggonStores.Shared.Billing.PlatformInvoiceOpsMeters.Name);
    }

    [Fact]
    public void Worker_EmitsParkedGaugesAndAlert()
    {
        var path = Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Services", "PlatformSubscriptionInvoiceService.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("PlatformInvoiceOpsMeters.ParkedGauge", text, StringComparison.Ordinal);
        Assert.Contains("PlatformInvoiceOpsMeters.OldestParkedAgeHoursGauge", text, StringComparison.Ordinal);
        Assert.Contains("PlatformInvoiceNeedsReceptorParked", text, StringComparison.Ordinal);
        Assert.Contains("park_class", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Controller_HidesBehindOpsFlag_OnThePlatformAdminSurface()
    {
        // Architect H1 keeps RequireRecentStepUp on PlatformAdminController only, so the #1266
        // routes live there (existing ops/admin surface) and are additionally hidden by the
        // Billing:PlatformInvoiceOpsEnabled flag.
        var path = Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Controllers", "PlatformAdminController.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("PlatformAdminAuthDefaults.PolicyName", text, StringComparison.Ordinal);
        Assert.Contains("RequireRecentStepUpPolicyName", text, StringComparison.Ordinal);
        Assert.Contains("PlatformInvoiceOpsEnabled", text, StringComparison.Ordinal);
        Assert.Contains("billing/invoice-hooks/needs-receptor", text, StringComparison.Ordinal);
        Assert.Contains("billing/invoice-hooks/{hookId:guid}/requeue-with-date", text, StringComparison.Ordinal);
        Assert.Contains("billing/invoice-hooks/{hookId:guid}/close-not-invoiceable", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("docs/runbooks/platform-invoice-parked-hooks.md")]
    [InlineData("ArggonManager/docs/runbooks/platform-invoice-parked-hooks.md")]
    public void Runbook_Exists(string relativePath)
    {
        Assert.True(File.Exists(Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public void Runbook_DocumentsTheResolutionAndTheNeverDoRules()
    {
        var path = Path.Combine(RepoRoot, "docs", "runbooks", "platform-invoice-parked-hooks.md");
        var text = File.ReadAllText(path);
        Assert.Contains("requeue-with-date", text, StringComparison.Ordinal);
        Assert.Contains("close-not-invoiceable", text, StringComparison.Ordinal);
        Assert.Contains("typing a CAE", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PlatformInvoiceOpsEnabled", text, StringComparison.Ordinal);
    }
}
