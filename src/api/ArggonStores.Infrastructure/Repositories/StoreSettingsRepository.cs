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

    public async Task<Guid?> FindStoreIdByMercadoPagoUserAsync(string? userIdentifier, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userIdentifier))
        {
            return null;
        }

        return await _context.StoreSettings
            .Where(ss => ss.MercadoPagoUserId == userIdentifier || ss.MercadoPagoCollectorId == userIdentifier)
            .Select(ss => (Guid?)ss.StoreId)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
