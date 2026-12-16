using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICustomerRepository : IRepository<Customer>
{
    Task<Customer?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<Customer?> GetWithAddressesAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAddressAsync(CustomerAddress address, CancellationToken cancellationToken = default);

    Task RemoveAddressesAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<int> ClearExpiredPasswordResetTokensAsync(int batchSize, CancellationToken cancellationToken = default);
}
