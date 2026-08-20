using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICartRepository : IRepository<EcommerceCart>
{
    Task<EcommerceCart?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceCart?> GetWithItemsTrackingAsync(Guid id, CancellationToken cancellationToken = default);
    Task<List<EcommerceCart>> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);
    void RemoveItems(IEnumerable<EcommerceCartItem> items);
    Task AddItemsAsync(IEnumerable<EcommerceCartItem> items, CancellationToken cancellationToken = default);
}
