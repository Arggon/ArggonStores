using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class FederatedStoreRepository : IFederatedStoreRepository
{
    private readonly PosDbContext _context;

    public FederatedStoreRepository(PosDbContext context)
    {
        _context = context;
    }

    public Task<FederatedStore?> GetByInstanceIdAsync(Guid instanceId, CancellationToken cancellationToken = default)
    {
        return _context.FederatedStores
            .FirstOrDefaultAsync(x => x.InstanceId == instanceId, cancellationToken);
    }

    public Task<FederatedStore?> GetActiveStoreBySubdomainAsync(string subdomain, DateTime minHeartbeatUtc, CancellationToken cancellationToken = default)
    {
        return _context.FederatedStores
            .AsNoTracking()
            .Where(x => x.Subdomain == subdomain
                && x.Status == FederatedStoreStatus.Active
                && x.LastHeartbeatUtc >= minHeartbeatUtc)
            .OrderByDescending(x => x.LastHeartbeatUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<List<FederatedStore>> GetActiveStoresAsync(DateTime minHeartbeatUtc, CancellationToken cancellationToken = default)
    {
        return _context.FederatedStores
            .AsNoTracking()
            .Where(x => x.Status == FederatedStoreStatus.Active && x.LastHeartbeatUtc >= minHeartbeatUtc)
            .OrderBy(x => x.StoreName)
            .ToListAsync(cancellationToken);
    }

    public Task<List<FederatedCatalogItem>> SearchActiveCatalogAsync(string query, DateTime minHeartbeatUtc, CancellationToken cancellationToken = default)
    {
        var searchPattern = $"%{query}%";

        return _context.FederatedCatalogItems
            .AsNoTracking()
            .Include(x => x.FederatedStore)
            .Where(x =>
                x.IsActive
                && x.Stock > 0
                && x.Price > 0
                && x.FederatedStore.Status == FederatedStoreStatus.Active
                && x.FederatedStore.LastHeartbeatUtc >= minHeartbeatUtc
                && (EF.Functions.ILike(x.Name, searchPattern)
                    || (x.Barcode != null && EF.Functions.ILike(x.Barcode, searchPattern))))
            .OrderBy(x => x.Name)
            .Take(200)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(FederatedStore store, CancellationToken cancellationToken = default)
    {
        await _context.FederatedStores.AddAsync(store, cancellationToken);
    }

    public async Task ReplaceCatalogItemsAsync(Guid federatedStoreId, IReadOnlyList<FederatedCatalogItem> items, CancellationToken cancellationToken = default)
    {
        var existing = await _context.FederatedCatalogItems
            .Where(x => x.FederatedStoreId == federatedStoreId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            _context.FederatedCatalogItems.RemoveRange(existing);
        }

        if (items.Count > 0)
        {
            await _context.FederatedCatalogItems.AddRangeAsync(items, cancellationToken);
        }
    }
}
