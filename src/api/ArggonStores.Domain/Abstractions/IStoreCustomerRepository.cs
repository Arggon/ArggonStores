using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

/// <summary>Order totals for one customer email in one store (online orders that were paid).</summary>
public sealed record StoreCustomerOrderStats(string Email, int OrderCount, decimal TotalSpent, DateTime? LastOrderAt);

public interface IStoreCustomerRepository : IRepository<StoreCustomer>
{
    Task<List<StoreCustomer>> GetByStoreAsync(Guid storeId, string? search, CancellationToken cancellationToken = default);
    Task<StoreCustomer?> GetForStoreAsync(Guid storeId, Guid id, CancellationToken cancellationToken = default);
    Task<bool> EmailExistsAsync(Guid storeId, string email, Guid? exceptId, CancellationToken cancellationToken = default);
    Task<Dictionary<string, StoreCustomerOrderStats>> GetOrderStatsAsync(Guid storeId, IReadOnlyCollection<string> emails, CancellationToken cancellationToken = default);
}
