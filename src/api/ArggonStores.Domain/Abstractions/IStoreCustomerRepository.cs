using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;


public sealed record StoreCustomerOrderStats(string Email, int OrderCount, decimal TotalSpent, DateTime? LastOrderAt);


public sealed record StoreCustomerSaleStats(Guid CustomerId, int SaleCount, decimal TotalSpent, DateTime? LastSaleAt);


public sealed record StoreCustomerHistoryRow(DateTime CreatedAtUtc, bool IsCounterSale, string Reference, decimal Total, string Status);

public interface IStoreCustomerRepository : IRepository<StoreCustomer>
{
    Task<List<StoreCustomer>> GetByStoreAsync(Guid storeId, string? search, CancellationToken cancellationToken = default);
    Task<StoreCustomer?> GetForStoreAsync(Guid storeId, Guid id, CancellationToken cancellationToken = default);
    Task<bool> EmailExistsAsync(Guid storeId, string email, Guid? exceptId, CancellationToken cancellationToken = default);
    Task<Dictionary<string, StoreCustomerOrderStats>> GetOrderStatsAsync(Guid storeId, IReadOnlyCollection<string> emails, CancellationToken cancellationToken = default);
    Task<Dictionary<Guid, StoreCustomerSaleStats>> GetSaleStatsAsync(Guid storeId, IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken = default);
    Task<List<StoreCustomerHistoryRow>> GetHistoryAsync(Guid storeId, Guid customerId, string? email, int take, CancellationToken cancellationToken = default);
}
