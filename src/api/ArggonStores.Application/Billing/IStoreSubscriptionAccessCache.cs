namespace ArggonStores.Application.Billing;






public interface IStoreSubscriptionAccessCache
{
    Task<StoreSubscriptionView?> GetAsync(Guid storeId, CancellationToken cancellationToken = default);
    void Invalidate(Guid storeId);
}
