using System.Text.Json;

namespace ArggonStores.Web.Services;

/// <summary>
/// localStorage shape for guest order tokens (key <c>order_token_{orderId}</c>).
/// New entries store an envelope <c>{"token":..,"createdAt":ISO-8601}</c> under the
/// same key so a storefront-boot sweep (storage.js <c>sweepStaleOrderTokens</c>) can
/// drop tokens of abandoned pending-payment orders (task
/// sweep-stale-guest-order-tokens-from-localstorage). Entries written before the
/// envelope existed were the bare token string: they remain consumable and are
/// removed by the consumption path (terminal payment status), but carry no
/// timestamp, so the sweep deliberately leaves them in place rather than guessing
/// an age.
/// </summary>
public static class OrderTokenStorage
{
    /// <summary>
    /// Retention window for envelope entries: long enough for any realistic
    /// MercadoPago retry window, short enough that abandoned orders don't
    /// accumulate valid credentials forever.
    /// </summary>
    public const int RetentionDays = 7;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string BuildKey(Guid orderId) => $"order_token_{orderId}";

    public static string ToStorageValue(string token, DateTimeOffset createdAt) =>
        JsonSerializer.Serialize(new OrderTokenEnvelope(token, createdAt), JsonOptions);

    /// <summary>
    /// Accepts both storage shapes: an envelope (extracts <c>token</c>) and the
    /// legacy plain token string (returned as-is). Corrupt envelopes yield null —
    /// they are neither consumable nor safe to treat as a legacy token.
    /// </summary>
    public static string? ExtractToken(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        if (stored[0] != '{')
        {
            // Legacy plain token. (Order tokens are opaque API strings; none of
            // them start with '{'.)
            return stored;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<OrderTokenEnvelope>(stored, JsonOptions);
            return string.IsNullOrEmpty(envelope?.Token) ? null : envelope.Token;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record OrderTokenEnvelope(string Token, DateTimeOffset CreatedAt);
}
