using System.Diagnostics.Metrics;
using ArggonStores.Shared.Retention;

namespace ArggonStores.Application.Export;

/// <summary>
/// Counters for best-effort <c>purge_state_mark_export_completed</c> failures.
/// A failed mark must never fail the merchant export (M57 / #1292).
/// </summary>
public static class ExportMarkMetrics
{
    public const string MeterName = ExportMarkMeters.Name;
    public const string FailedCounterName = "retention.export_mark.failed";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> Failed =
        Meter.CreateCounter<long>(FailedCounterName);

    public static void RecordFailure() => Failed.Add(1);

    /// <summary>
    /// Reads <c>SqlState</c> from a Postgres exception (or a wrapper) without
    /// taking an Npgsql dependency in Application.
    /// </summary>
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
