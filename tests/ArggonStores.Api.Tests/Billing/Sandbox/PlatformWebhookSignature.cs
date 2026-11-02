using System.Security.Cryptography;
using System.Text;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// Platform subscription webhook HMAC helper for the #976 sandbox matrix.
/// Same manifest algorithm as shopper <c>MercadoPagoWebhookController</c>
/// (<c>id;request-id;ts;</c> + HMAC-SHA256 hex), but keyed with the
/// <b>platform</b> webhook secret (design-973 Slice 3 §6.2). Live MP stays
/// off every-PR CI — this signs fixtures only.
/// </summary>
public static class PlatformWebhookSignature
{
    public const string DefaultRequestId = "req-sandbox-976";

    /// <summary>
    /// Build <c>ts</c> + <c>v1</c> for an <c>x-signature</c> header.
    /// </summary>
    public static (string Ts, string V1) Sign(
        string dataId,
        string secret,
        DateTimeOffset? signedAt = null,
        string requestId = DefaultRequestId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataId);
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        var ts = (signedAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString();
        var parts = new List<string>
        {
            $"id:{dataId.ToLowerInvariant()}",
            $"request-id:{requestId}",
            $"ts:{ts}",
        };
        var manifest = string.Join(';', parts) + ";";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var v1 = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest)))
            .ToLowerInvariant();
        return (ts, v1);
    }

    /// <summary>Format the <c>x-signature</c> header value.</summary>
    public static string FormatHeader(string ts, string v1) => $"ts={ts},v1={v1}";

    /// <summary>
    /// True when <paramref name="header"/> verifies under any of
    /// <paramref name="secrets"/> (rotation overlap window).
    /// </summary>
    public static bool TryVerify(
        string header,
        string dataId,
        IEnumerable<string> secrets,
        string requestId = DefaultRequestId,
        TimeSpan? maxAge = null,
        DateTimeOffset? now = null)
    {
        if (!TryParse(header, out var ts, out var v1))
            return false;

        var ageLimit = maxAge ?? TimeSpan.FromHours(24);
        var clock = now ?? DateTimeOffset.UtcNow;
        var signedAt = DateTimeOffset.FromUnixTimeSeconds(ts);
        if (clock - signedAt > ageLimit || signedAt - clock > TimeSpan.FromMinutes(5))
            return false;

        foreach (var secret in secrets)
        {
            if (string.IsNullOrWhiteSpace(secret))
                continue;
            var expected = Sign(dataId, secret, signedAt, requestId).V1;
            if (CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(expected),
                    Encoding.UTF8.GetBytes(v1)))
                return true;
        }

        return false;
    }

    public static bool TryParse(string header, out long ts, out string v1)
    {
        ts = 0;
        v1 = string.Empty;
        if (string.IsNullOrWhiteSpace(header))
            return false;

        string? tsRaw = null;
        string? v1Raw = null;
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = part[..eq].Trim();
            var val = part[(eq + 1)..].Trim();
            if (key.Equals("ts", StringComparison.OrdinalIgnoreCase))
                tsRaw = val;
            else if (key.Equals("v1", StringComparison.OrdinalIgnoreCase))
                v1Raw = val;
        }

        if (tsRaw is null || v1Raw is null || !long.TryParse(tsRaw, out ts))
            return false;
        v1 = v1Raw.ToLowerInvariant();
        return true;
    }
}
