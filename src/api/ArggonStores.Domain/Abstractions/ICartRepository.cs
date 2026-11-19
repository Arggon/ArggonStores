using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICartRepository : IRepository<EcommerceCart>
{
    Task<EcommerceCart?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceCart?> GetWithItemsTrackingAsync(Guid id, CancellationToken cancellationToken = default);
    Task<List<EcommerceCart>> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);
    void RemoveItems(IEnumerable<EcommerceCartItem> items);
    Task AddItemsAsync(IEnumerable<EcommerceCartItem> items, CancellationToken cancellationToken = default);
    /// <summary>
    /// Detaches the customer identity from any cart they own (account deletion, #742):
    /// customer id and customer email are cleared; cart rows/items stay anonymous.
    /// </summary>
    Task AnonymizeCustomerCartsAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<bool> TryUpdateWithVersionAsync(
        Guid cartId,
        uint expectedVersion,
        decimal subTotal,
        decimal taxTotal,
        decimal total,
        string? customerEmail,
        DateTime updatedAt,
        CancellationToken cancellationToken = default);
}
