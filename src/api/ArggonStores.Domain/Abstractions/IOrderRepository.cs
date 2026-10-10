using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IOrderRepository : IRepository<EcommerceOrder>
{
    Task<EcommerceOrder?> GetByTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<(List<EcommerceOrder> Items, int TotalCount)> GetOrdersPaginatedAsync(string? status, int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetWithTransactionsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetLatestUnclaimedByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<(List<EcommerceOrder> Items, int TotalCount)> GetByCustomerPaginatedAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetByCustomerAndIdAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);
}
