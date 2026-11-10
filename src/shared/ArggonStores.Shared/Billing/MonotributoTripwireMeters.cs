namespace ArggonStores.Shared.Billing;

/// <summary>
/// #974 / #1273: OpenTelemetry meter name for the monotributo tripwire skip and alert counters.
/// Shared so ServiceDefaults registration and the tracker Meter stay in lockstep.
/// </summary>
public static class MonotributoTripwireMeters
{
    public const string Name = "ArggonStores.Billing.MonotributoTripwire";
}
