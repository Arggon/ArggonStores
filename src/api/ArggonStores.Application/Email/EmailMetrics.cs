using System.Diagnostics.Metrics;

namespace ArggonStores.Application.Email;

/// <summary>#1005b Architect H2: email outcome counters (message_type + error_code tags).</summary>
public static class EmailMetrics
{
    public const string MeterName = "ArggonStores.Email";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static readonly Counter<long> Sends = Meter.CreateCounter<long>(
        "email.sends",
        unit: "{send}",
        description: "Email send attempts by outcome.");

    public static void RecordSucceeded(string messageType) =>
        Sends.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "succeeded"),
            new KeyValuePair<string, object?>("error_code", ""));

    public static void RecordFailed(string messageType, string errorCode) =>
        Sends.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "failed"),
            new KeyValuePair<string, object?>("error_code", string.IsNullOrWhiteSpace(errorCode) ? "unknown" : errorCode));

    public static void RecordUnknown(string messageType, string errorCode) =>
        Sends.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "unknown"),
            new KeyValuePair<string, object?>("error_code", string.IsNullOrWhiteSpace(errorCode) ? "ambiguous" : errorCode));
}
