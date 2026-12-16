using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Clean.Api;

public static class Telemetry
{
    public const string SourceName = "Clean.Orders";
    public static readonly ActivitySource ActivitySource = new(SourceName);
    public static readonly Meter Meter = new(SourceName);
    public static readonly Counter<long> OrdersCreated = Meter.CreateCounter<long>("clean.orders.created");
}
