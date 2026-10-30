using ArggonStores.Application.Billing;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Enums;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Hubs;

public class SignalROrderChangedPublisher : IOrderChangedPublisher
{
    private readonly IHubContext<OrdersHub> _hubContext;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IStoreAccessEvaluator _evaluator;
    private readonly BillingOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<SignalROrderChangedPublisher> _logger;

    public SignalROrderChangedPublisher(
        IHubContext<OrdersHub> hubContext,
        IStoreSubscriptionAccessCache accessCache,
        IStoreAccessEvaluator evaluator,
        IOptions<BillingOptions> options,
        TimeProvider time,
        ILogger<SignalROrderChangedPublisher> logger)
    {
        _hubContext = hubContext;
        _accessCache = accessCache;
        _evaluator = evaluator;
        _options = options.Value;
        _time = time;
        _logger = logger;
    }

    public async Task PublishAsync(Guid? storeId, Guid orderId, string status, CancellationToken ct = default)
    {
        if (storeId is null)
        {
            return;
        }

        // Security P2: re-check access on send so a connection opened before
        // Suspended/BillingOnly does not keep receiving OrderChanged.
        if (_options.SubscriptionsEnabled && !await StoreMayReceiveOpsEventsAsync(storeId.Value, ct))
        {
            _logger.LogInformation(
                "Skipping OrderChanged for store {StoreId}: subscription caps deny ops.",
                storeId);
            return;
        }

        await _hubContext.Clients.Group($"store-{storeId}").SendAsync("OrderChanged", orderId, status, ct);
    }

    private async Task<bool> StoreMayReceiveOpsEventsAsync(Guid storeId, CancellationToken ct)
    {
        var view = await _accessCache.GetAsync(storeId, ct);
        view ??= StoreSubscriptionView.FromRaw(
            SubscriptionStatus.Cancelled,
            null,
            null,
            DateTime.UnixEpoch);
        var caps = _evaluator.Evaluate(view, _time.GetUtcNow().UtcDateTime);
        return caps.CanBrowseStorefront || caps.CanCreatePosSale;
    }
}
