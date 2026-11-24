using ArggonStores.Application.Billing;

namespace ArggonStores.Tests.Billing.Constancia;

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
    public void BillingOptions_ExposesConstanciaViewToggle()
    {
        var prop = typeof(BillingOptions).GetProperty("ConstanciaViewEnabled");
        Assert.NotNull(prop);
        Assert.Equal(typeof(bool), prop!.PropertyType);
    }
}
