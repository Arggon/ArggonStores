using System.Diagnostics;

namespace ArggonStores.Api.HealthChecks;

public sealed record ProcessStartTime(DateTime Utc)
{
    public static ProcessStartTime OfCurrentProcess()
    {
        using var process = Process.GetCurrentProcess();
        return new(process.StartTime.ToUniversalTime());
    }
}
