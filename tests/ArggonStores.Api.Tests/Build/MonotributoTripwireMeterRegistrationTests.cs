using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Shared.Billing;

namespace ArggonStores.Tests.Build;

/// <summary>#1273: tripwire skip/alert counters are exported only if ServiceDefaults registers the shared meter name.</summary>
public class MonotributoTripwireMeterRegistrationTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void MeterName_IsTheSharedConstant()
    {
        Assert.Equal(MonotributoTripwireMeters.Name, MonotributoTripwireTracker.MeterName);
        Assert.Equal("ArggonStores.Billing.MonotributoTripwire", MonotributoTripwireMeters.Name);
    }

    [Fact]
    public void ServiceDefaults_Registers_MonotributoTripwireMeter()
    {
        var path = Path.Combine(RepoRoot, "aspire/ArggonStores.ServiceDefaults/Extensions.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("AddMeter(MonotributoTripwireMeters.Name)", text, StringComparison.Ordinal);
        Assert.Contains("AddOtlpExporter", text, StringComparison.Ordinal);
        Assert.DoesNotContain("""AddMeter("ArggonStores.Billing.MonotributoTripwire")""", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Tracker_Uses_SharedMeterConstant()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Application/Billing/Monotributo/MonotributoTripwireTracker.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("MeterName = MonotributoTripwireMeters.Name", text, StringComparison.Ordinal);
        Assert.Contains("""new(MeterName, "1.0.0")""", text, StringComparison.Ordinal);
    }
}
