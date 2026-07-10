using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreRepository : Repository<Store>, IStoreRepository
{
    public StoreRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<Store?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default)
    {
        return await _context.Stores
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Subdomain == subdomain, cancellationToken);
    }

    public async Task<bool> ExistsAnyAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Stores.AnyAsync(cancellationToken);
    }
}
