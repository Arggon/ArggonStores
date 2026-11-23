using System.Text.Json;

namespace ArggonStores.Domain.Webhooks;







public static class WebhookRequeuePolicy
{

    public const int MaxBodyBytes = 64 * 1024;






    public static string DeliveryKey(string rawPayload)
    {
        try
        {
            using var document = JsonDocument.Parse(rawPayload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return rawPayload;
            }

            var id = root.TryGetProperty("id", out var idElement)
                ? idElement.ValueKind == JsonValueKind.String ? idElement.GetString()?.Trim() : idElement.GetRawText()
                : null;
            var action = root.TryGetProperty("action", out var actionElement) && actionElement.ValueKind == JsonValueKind.String
                ? actionElement.GetString()?.Trim().ToLowerInvariant()
                : null;

            return $"{id}|{action}";
        }
        catch (JsonException)
        {
            return rawPayload;
        }
    }
}


public enum WebhookRequeueResult
{

    NotEligible,


    Duplicate,


    Coalesced,


    Requeued,


    Deferred,






    Throttled,


    Contended,
}
