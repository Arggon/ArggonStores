using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreSettingsRepository : Repository<StoreSettings>, IStoreSettingsRepository
{
    public StoreSettingsRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<StoreSettings?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreSettings
            .FirstOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken);
    }
}
