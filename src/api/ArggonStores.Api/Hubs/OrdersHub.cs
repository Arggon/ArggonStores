using ArggonStores.Api.Extensions;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Hubs;

[Authorize(Roles = "Manager,Cashier")]
public class OrdersHub : Hub
{
    private readonly ILogger<OrdersHub> _logger;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IStoreAccessEvaluator _evaluator;
    private readonly BillingOptions _options;
    private readonly TimeProvider _time;

    public OrdersHub(
        ILogger<OrdersHub> logger,
        IStoreSubscriptionAccessCache accessCache,
        IStoreAccessEvaluator evaluator,
        IOptions<BillingOptions> options,
        TimeProvider time)
    {
        _logger = logger;
        _accessCache = accessCache;
        _evaluator = evaluator;
        _options = options.Value;
        _time = time;
    }

    public override async Task OnConnectedAsync()
    {
        var storeId = Context.User!.GetStoreId();
        if (storeId is null)
        {
            Context.Abort();
            return;
        }

        if (_options.SubscriptionsEnabled)
        {
            var view = await _accessCache.GetAsync(storeId.Value, Context.ConnectionAborted);
            view ??= StoreSubscriptionView.FromRaw(
                SubscriptionStatus.Cancelled,
                null,
                null,
                DateTime.UnixEpoch);
            var caps = _evaluator.Evaluate(view, _time.GetUtcNow().UtcDateTime);
            // Orders hub is ops: require browse or POS sale.
            if (!caps.CanBrowseStorefront && !caps.CanCreatePosSale)
            {
                _logger.LogInformation(
                    "OrdersHub refused connection for store {StoreId}: subscription caps deny ops.",
                    storeId);
                Context.Abort();
                return;
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, $"store-{storeId}");

        // Issue #260: best-effort ack so clients (and tests) know the group join
        // has completed server-side; a group send racing the join is silently dropped.
        try
        {
            await Clients.Caller.SendAsync("storeJoined", storeId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send storeJoined ack for store {StoreId}", storeId);
        }

        await base.OnConnectedAsync();
    }
}
