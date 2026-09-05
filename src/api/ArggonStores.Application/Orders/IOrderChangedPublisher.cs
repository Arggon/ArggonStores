namespace ArggonStores.Application.Orders;

public interface IOrderChangedPublisher
{
    Task PublishAsync(Guid? storeId, Guid orderId, string status, CancellationToken ct = default);
}
