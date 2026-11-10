using ArggonStores.Application.Billing;
using ArggonStores.Shared.Billing;

namespace ArggonStores.Tests.Build;

/// <summary>
/// #1276: arrepentimiento refund counters are exported only if ServiceDefaults
/// registers the shared meter name.
/// </summary>
public class ArrepentimientoRefundMeterRegistrationTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void MeterName_IsTheSharedConstant()
    {
        Assert.Equal(ArrepentimientoRefundMeters.Name, ArrepentimientoRefundTracker.MeterName);
        Assert.Equal("ArggonStores.Billing.ArrepentimientoRefund", ArrepentimientoRefundMeters.Name);
    }

    [Fact]
    public void ServiceDefaults_Registers_ArrepentimientoRefundMeter()
    {
        var path = Path.Combine(RepoRoot, "aspire/ArggonStores.ServiceDefaults/Extensions.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("AddMeter(ArrepentimientoRefundMeters.Name)", text, StringComparison.Ordinal);
        Assert.Contains("AddOtlpExporter", text, StringComparison.Ordinal);
        Assert.DoesNotContain("""AddMeter("ArggonStores.Billing.ArrepentimientoRefund")""", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Tracker_Uses_SharedMeterConstant()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Application/Billing/ArrepentimientoRefundTracker.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("MeterName = ArrepentimientoRefundMeters.Name", text, StringComparison.Ordinal);
        Assert.Contains("""new(MeterName, "1.0.0")""", text, StringComparison.Ordinal);
    }
}
