using ArggonStores.Application.Export;
using ArggonStores.Shared.Retention;

namespace ArggonStores.Tests.Build;

/// <summary>#1292: export-mark failure counters are exported only if ServiceDefaults registers the shared meter name.</summary>
public class ExportMarkMeterRegistrationTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void MeterName_IsTheSharedConstant()
    {
        Assert.Equal(ExportMarkMeters.Name, ExportMarkMetrics.MeterName);
        Assert.Equal("ArggonStores.Retention.ExportMark", ExportMarkMeters.Name);
        Assert.Equal("retention.export_mark.failed", ExportMarkMetrics.FailedCounterName);
    }

    [Fact]
    public void ServiceDefaults_Registers_ExportMarkMeter()
    {
        var path = Path.Combine(RepoRoot, "aspire/ArggonStores.ServiceDefaults/Extensions.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("AddMeter(ExportMarkMeters.Name)", text, StringComparison.Ordinal);
        Assert.Contains("AddOtlpExporter", text, StringComparison.Ordinal);
        Assert.DoesNotContain("""AddMeter("ArggonStores.Retention.ExportMark")""", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Metrics_Uses_SharedMeterConstant()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Application/Export/ExportMarkMetrics.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("MeterName = ExportMarkMeters.Name", text, StringComparison.Ordinal);
        Assert.Contains("""new(MeterName, "1.0.0")""", text, StringComparison.Ordinal);
        Assert.Contains("""CreateCounter<long>(FailedCounterName)""", text, StringComparison.Ordinal);
    }
}
