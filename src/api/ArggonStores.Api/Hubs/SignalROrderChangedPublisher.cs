using ArggonStores.Application.Orders;
using Microsoft.AspNetCore.SignalR;

namespace ArggonStores.Api.Hubs;

public class SignalROrderChangedPublisher : IOrderChangedPublisher
{
    private readonly IHubContext<OrdersHub> _hubContext;

    public SignalROrderChangedPublisher(IHubContext<OrdersHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public async Task PublishAsync(Guid? storeId, Guid orderId, string status, CancellationToken ct = default)
    {
        if (storeId is null)
        {
            return;
        }

        await _hubContext.Clients.Group($"store-{storeId}").SendAsync("OrderChanged", orderId, status, ct);
    }
}
