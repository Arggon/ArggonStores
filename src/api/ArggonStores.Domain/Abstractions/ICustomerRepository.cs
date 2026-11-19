using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICustomerRepository : IRepository<Customer>
{
    /// <summary>Gets a customer by already-normalized (trimmed, lowercase) email.</summary>
    Task<Customer?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Gets an active-or-inactive customer by id together with its saved addresses (tracked).</summary>
    Task<Customer?> GetWithAddressesAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Inserts a new saved address (explicit Added state; the address has a client-generated key).</summary>
    Task AddAddressAsync(CustomerAddress address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes every saved address of the customer (account-deletion anonymization, #742).
    /// Set-based delete so the tracked aggregate does not need to load them first.
    /// </summary>
    Task RemoveAddressesAsync(Guid customerId, CancellationToken cancellationToken = default);
}
