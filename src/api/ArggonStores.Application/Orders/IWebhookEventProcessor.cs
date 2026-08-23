using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Orders;

public sealed class WebhookEventProcessingResult
{
    private WebhookEventProcessingResult()
    {
    }

    public bool Succeeded { get; private init; }

    public bool IsRetryableFailure { get; private init; }

    public string? Error { get; private init; }

    public static WebhookEventProcessingResult Processed { get; } = new() { Succeeded = true };

    public static WebhookEventProcessingResult PermanentFailure(string error) => new() { Succeeded = false, IsRetryableFailure = false, Error = error };

    public static WebhookEventProcessingResult RetryableFailure(string error) => new() { Succeeded = false, IsRetryableFailure = true, Error = error };
}

public interface IWebhookEventProcessor
{
    Task<WebhookEventProcessingResult> ProcessAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);
}
