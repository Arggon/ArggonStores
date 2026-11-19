using System.Diagnostics.Metrics;

namespace ArggonStores.Application.Email;

/// <summary>#1005b Architect M4: email outcome counters (message_type + bounded error_code tags).</summary>
public static class EmailMetrics
{
    public const string MeterName = "ArggonStores.Email";

    /// <summary>Allowlisted error_code tag values — anything else maps to <c>other</c>.</summary>
    public static readonly IReadOnlySet<string> AllowedErrorCodes = new HashSet<string>(StringComparer.Ordinal)
    {
        "",
        "unknown",
        "ambiguous",
        "other",
        "no-email",
        "send-failed",
        "missing-idempotency-key",
        "retries-exhausted",
        "acs-failed",
        "start-failed",
        "provider-off",
        "provider-log",
        "http-429",
        "http-5xx",
        "http-4xx",
        "timeout",
        "unknown-result",
        "start-failed-retried",
        "retry-window-elapsed",
        "retry-cap-reached",
        "stale-unknown",
    };

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static readonly Counter<long> Sends = Meter.CreateCounter<long>(
        "email.sends",
        unit: "{send}",
        description: "Email send attempts by outcome.");

    private static readonly Counter<long> Retries = Meter.CreateCounter<long>(
        "email.send_retries",
        unit: "{retry}",
        description: "Email send retries after a retryable transport failure.");

    private static readonly Counter<long> StaleUnknown = Meter.CreateCounter<long>(
        "email.stale_unknown",
        unit: "{send}",
        description: "Unknown sends older than the reconcile window (Reviewer L-n3).");

    public static string BoundErrorCode(string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
            return "unknown";
        var trimmed = errorCode.Trim();
        return AllowedErrorCodes.Contains(trimmed) ? trimmed : "other";
    }

    public static void RecordSucceeded(string messageType) =>
        Sends.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "succeeded"),
            new KeyValuePair<string, object?>("error_code", ""));

    public static void RecordFailed(string messageType, string errorCode) =>
        Sends.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "failed"),
            new KeyValuePair<string, object?>("error_code", BoundErrorCode(errorCode)));

    public static void RecordUnknown(string messageType, string errorCode) =>
        Sends.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "unknown"),
            new KeyValuePair<string, object?>("error_code", BoundErrorCode(errorCode)));

    public static void RecordRetried(string messageType, string errorCode) =>
        Retries.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "retried"),
            new KeyValuePair<string, object?>("error_code", BoundErrorCode(errorCode)));

    /// <summary>Reviewer L-n3: Unknown-with-operation-id past the 24h window.</summary>
    public static void RecordStaleUnknown(string messageType) =>
        StaleUnknown.Add(1, new KeyValuePair<string, object?>("message_type", messageType),
            new KeyValuePair<string, object?>("outcome", "stale_unknown"),
            new KeyValuePair<string, object?>("error_code", "stale-unknown"));
}
