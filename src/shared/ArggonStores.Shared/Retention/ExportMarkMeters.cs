namespace ArggonStores.Shared.Retention;

/// <summary>
/// OpenTelemetry meter name for best-effort merchant-export purge markers (M57 / #1292).
/// Shared so ServiceDefaults registration and the Application meter stay in lockstep.
/// </summary>
public static class ExportMarkMeters
{
    public const string Name = "ArggonStores.Retention.ExportMark";
}
