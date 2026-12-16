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
        return await _context.Customers
            .FirstOrDefaultAsync(c => c.Email == email, cancellationToken);
    }

    public async Task<Customer?> GetWithAddressesAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Customers
            .Include(c => c.Addresses)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task AddAddressAsync(CustomerAddress address, CancellationToken cancellationToken = default)
    {
        await _context.CustomerAddresses.AddAsync(address, cancellationToken);
    }

    public async Task RemoveAddressesAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        await _context.CustomerAddresses
            .Where(a => a.CustomerId == customerId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> ClearExpiredPasswordResetTokensAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var expired = await _context.Customers
            .Where(c => c.PasswordResetTokenExpiresAt != null && c.PasswordResetTokenExpiresAt < now)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        foreach (var customer in expired)
        {
            customer.ClearPasswordResetToken();
        }
        return expired.Count;
    }
}
