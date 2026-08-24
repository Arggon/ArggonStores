using ArggonStores.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ArggonStores.Api.Hubs;

[Authorize(Roles = "Manager,Cashier")]
public class OrdersHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var storeId = Context.User!.GetStoreId();
        if (storeId is not null)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"store-{storeId}");
        }

        await base.OnConnectedAsync();
    }
}
