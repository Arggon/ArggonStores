using System.Diagnostics.Metrics;
using ArggonStores.Shared.Retention;

namespace ArggonStores.Application.Export;





public static class ExportMarkMetrics
{
    public const string MeterName = ExportMarkMeters.Name;
    public const string FailedCounterName = "retention.export_mark.failed";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> Failed =
        Meter.CreateCounter<long>(FailedCounterName);

    public static void RecordFailure() => Failed.Add(1);





    internal static string? GetSqlState(Exception exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            var value = ex.GetType().GetProperty("SqlState")?.GetValue(ex);
            if (value is string sqlState && sqlState.Length > 0)
                return sqlState;
        }

        return null;
    }
}
