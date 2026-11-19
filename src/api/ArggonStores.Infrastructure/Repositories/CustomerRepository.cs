using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class CustomerRepository : Repository<Customer>, ICustomerRepository
{
    public CustomerRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<Customer?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        // Tracked on purpose: login lockout counters, password resets and profile
        // updates mutate the loaded customer and rely on the unit of work to persist.
        return await _context.Customers
            .FirstOrDefaultAsync(c => c.Email == email, cancellationToken);
    }

    public async Task<Customer?> GetWithAddressesAsync(Guid id, CancellationToken cancellationToken = default)
    {
        // Tracked for the same reason as GetByEmailAsync: address management mutates
        // the aggregate (add/update/remove/default) under the unit of work.
        return await _context.Customers
            .Include(c => c.Addresses)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task AddAddressAsync(CustomerAddress address, CancellationToken cancellationToken = default)
    {
        // Explicit Add: attaching through the navigation collection would track the
        // address as Modified (its key is already set) instead of Added.
        await _context.CustomerAddresses.AddAsync(address, cancellationToken);
    }

    public async Task RemoveAddressesAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        await _context.CustomerAddresses
            .Where(a => a.CustomerId == customerId)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
