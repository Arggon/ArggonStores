using System.Text.Json;
using Microsoft.JSInterop;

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

    /// <summary>
    /// Boot-time sweep of stale envelope entries (task
    /// sweep-stale-guest-order-tokens-from-localstorage): every storefront boot drops
    /// entries older than <see cref="RetentionDays"/>, so tokens of abandoned
    /// pending-payment orders don't persist forever. Failures are non-fatal — the
    /// calling page must still load. Moved here from the storefront catalog
    /// (task-split-storefront-catalog-data-plane): this class owns the envelope
    /// contract, so the sweep lives next to it.
    /// </summary>
    /// <remarks>
    /// The storage.js module is imported dynamically — this predates the
    /// instance-scoped LocalStorage refactor (task
    /// de-static-localstorage-module-cache-for-test-isolation) and stays on its own
    /// import because LocalStorage does not wrap sweepStaleOrderTokens; unlike the
    /// old static cache, this per-call import leaks nothing between tests. A null
    /// module in Loose-mode test doubles means the sweep is a no-op. Unparsable
    /// (legacy plain or corrupt) entries are left for the consumption path — see
    /// <see cref="ExtractToken"/>.
    /// </remarks>
    public static async Task SweepStaleOrderTokensAsync(IJSRuntime jsRuntime, ILogger logger)
    {
        try
        {
            var module = await jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/storage.js");
            if (module is null)
            {
                return;
            }

            // sweepStaleOrderTokens returns the removed keys (string[]) — an
            // InvokeAsync<int> here threw an unmapped JsonException on every
            // storefront load (bug-storefront-crash-on-weight-entry-and-checkout).
            await module.InvokeAsync<string[]>(
                "sweepStaleOrderTokens",
                TimeSpan.FromDays(RetentionDays).TotalMilliseconds);
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "Order token sweep failed");
        }
        catch (JSDisconnectedException)
        {
            // Circuit/tab gone — nothing left to sweep.
        }
        catch (ObjectDisposedException)
        {
            // Disposed during the sweep — expected teardown race, not an error.
        }
    }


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
