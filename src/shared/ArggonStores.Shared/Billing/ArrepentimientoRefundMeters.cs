namespace ArggonStores.Shared.Billing;

/// <summary>
/// OpenTelemetry meter name for arrepentimiento refund counters
/// (unknown, in-flight stale, overdue, retry cap, succeeded, failed).
/// Shared so ServiceDefaults registration and the tracker Meter stay in lockstep.
/// </summary>
public static class ArrepentimientoRefundMeters
{
    public const string Name = "ArggonStores.Billing.ArrepentimientoRefund";
}
