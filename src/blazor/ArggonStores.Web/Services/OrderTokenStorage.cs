using System.Text.Json;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;












public static class OrderTokenStorage
{





    public const int RetentionDays = 7;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);




















    public static async Task SweepStaleOrderTokensAsync(IJSRuntime jsRuntime, ILogger logger)
    {
        try
        {
            var module = await jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/storage.js");
            if (module is null)
            {
                return;
            }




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

        }
        catch (ObjectDisposedException)
        {

        }
    }


    public static string BuildKey(Guid orderId) => $"order_token_{orderId}";

    public static string ToStorageValue(string token, DateTimeOffset createdAt) =>
        JsonSerializer.Serialize(new OrderTokenEnvelope(token, createdAt), JsonOptions);






    public static string? ExtractToken(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        if (stored[0] != '{')
        {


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
