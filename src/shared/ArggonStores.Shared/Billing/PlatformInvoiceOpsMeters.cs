namespace ArggonStores.Shared.Billing;

/// <summary>
/// #1266 ops visibility (<c>task-1266-needsreceptor-out-of-window-ops</c>): OpenTelemetry meter
/// name for the parked <c>NeedsReceptor</c> hook gauges. Shared so the
/// ServiceDefaults registration and the platform invoice worker stay in lockstep.
/// </summary>
public static class PlatformInvoiceOpsMeters
{
    public const string Name = "ArggonStores.Billing.PlatformInvoiceOps";

    /// <summary>Gauge: parked NeedsReceptor hooks by class (<c>park_class</c> = data|ops).</summary>
    public const string ParkedGauge = "platform.invoice.needs_receptor_parked";

    /// <summary>Gauge: age in hours of the oldest parked NeedsReceptor hook (0 when none).</summary>
    public const string OldestParkedAgeHoursGauge = "platform.invoice.needs_receptor_oldest_age_hours";
}
