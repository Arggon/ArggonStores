using ArggonStores.Application.Billing;

namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>
/// #1207 Legal: once ConstanciaViewEnabled is on, it must never be turned off.
/// Documented in runbook + BillingOptions; default stays false in appsettings.
/// </summary>
public class ConstanciaViewStickyRuleTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void Appsettings_DefaultsConstanciaViewEnabled_ToFalse()
    {
        var path = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "appsettings.json");
        var json = File.ReadAllText(path);
        Assert.Contains("\"ConstanciaViewEnabled\": false", json, StringComparison.Ordinal);
        Assert.False(new BillingOptions().ConstanciaViewEnabled);
    }

    [Fact]
    public void Runbook_DocumentsStickyNeverTurnOff_AndListGetWriteSideEffect()
    {
        var path = Path.Combine(RepoRoot, "docs", "runbooks", "constancia-mi-suscripcion.md");
        Assert.True(File.Exists(path), $"Missing runbook {path}");
        var text = File.ReadAllText(path);
        Assert.Contains("must never be turned off", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MarkAvailableAsync", text, StringComparison.Ordinal);
        Assert.Contains("ConstanciaViewEnabled", text, StringComparison.Ordinal);
    }

    [Fact]
    public void BillingOptions_XmlDoc_MentionsStickyRule()
    {
        var path = Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "BillingOptions.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("Sticky:", text, StringComparison.Ordinal);
        Assert.Contains("never", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("constancia-mi-suscripcion.md", text, StringComparison.Ordinal);
    }
}
