using ArggonStores.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ArggonStores.Api.Hubs;

[Authorize(Roles = "Manager,Cashier")]
public class OrdersHub : Hub
{
    private readonly ILogger<OrdersHub> _logger;

    public OrdersHub(ILogger<OrdersHub> logger)
    {
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var storeId = Context.User!.GetStoreId();
        if (storeId is not null)
        {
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
        }

        await base.OnConnectedAsync();
    }
}
