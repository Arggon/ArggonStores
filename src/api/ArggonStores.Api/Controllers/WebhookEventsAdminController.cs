using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/webhooks/events")]
[Authorize(Roles = "Manager")]
[RequireStore]
public class WebhookEventsAdminController : ControllerBase
{
    private const int DefaultTake = 50;
    private const int MaxTake = 200;

    private readonly IWebhookEventRepository _webhookEventRepository;
    private readonly ILogger<WebhookEventsAdminController> _logger;

    public WebhookEventsAdminController(
        IWebhookEventRepository webhookEventRepository,
        ILogger<WebhookEventsAdminController> logger)
    {
        _webhookEventRepository = webhookEventRepository;
        _logger = logger;
    }

    [HttpGet("failed")]
    public async Task<IActionResult> ListFailed([FromQuery] int take = DefaultTake)
    {
        // Second guard behind [RequireStore]: it already returns 403 without a StoreId claim.
        if (User.GetStoreId() is not Guid storeId)
        {
            return Forbid();
        }

        var effectiveTake = take < 1 ? DefaultTake : Math.Min(take, MaxTake);

        var failedEvents = await _webhookEventRepository.ListFailedAsync(storeId, effectiveTake);

        var response = failedEvents
            .Select(we => new FailedWebhookEventResponse(
                we.Id,
                we.Provider,
                we.ProviderReference,
                we.RetryCount,
                we.LastError,
                we.CreatedAt,
                we.UpdatedAt))
            .ToList();

        _logger.LogInformation(
            "Listed {Count} failed webhook events for inspection.",
            response.Count);

        return Ok(response);
    }

    [HttpPost("{id:guid}/requeue")]
    [StoreAccessAllow(StoreAccessAllowKind.Support)]
    public async Task<IActionResult> Requeue(Guid id)
    {
        // Second guard behind [RequireStore]: it already returns 403 without a StoreId claim.
        if (User.GetStoreId() is not Guid storeId)
        {
            return Forbid();
        }

        // Another store's or a store-less event returns 404, same as an unknown id (#730).
        var webhookEvent = await _webhookEventRepository.GetByIdForStoreAsync(id, storeId);
        if (webhookEvent is null)
        {
            _logger.LogWarning("Requeue requested for unknown webhook event {EventId}.", id);
            return NotFound();
        }

        if (webhookEvent.Status != WebhookEventStatus.Failed)
        {
            _logger.LogWarning(
                "Requeue rejected for webhook event {EventId} ({ProviderReference}): current status is {Status}, only Failed events can be requeued.",
                id,
                webhookEvent.ProviderReference,
                webhookEvent.Status);
            return Conflict($"Only failed webhook events can be requeued (current status: {webhookEvent.Status}).");
        }

        webhookEvent.Requeue();
        await _webhookEventRepository.SaveAsync();

        _logger.LogInformation(
            "Requeued webhook event {EventId} ({ProviderReference}); it is now Pending and eligible for immediate processing.",
            id,
            webhookEvent.ProviderReference);

        return Ok();
    }

    private sealed record FailedWebhookEventResponse(
        Guid Id,
        string Provider,
        string ProviderReference,
        int RetryCount,
        string? LastError,
        DateTime CreatedAt,
        DateTime? UpdatedAt);
}
