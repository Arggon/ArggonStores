using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreInventoryRepository : Repository<StoreInventory>, IStoreInventoryRepository
{
    public StoreInventoryRepository(PosDbContext context) : base(context)
    {
    }

    public override void Update(StoreInventory entity)
    {
        var tracked = _context.StoreInventories.Local.FirstOrDefault(si => si.Id == entity.Id);

        if (tracked is not null && !ReferenceEquals(tracked, entity))
        {
            var entry = _context.Entry(tracked);
            tracked.SetStock(entity.Stock, entity.MinStock);
            entry.Property(si => si.RowVersion).OriginalValue = entity.RowVersion;
            entry.State = EntityState.Modified;
            return;
        }

        base.Update(entity);
    }

    public async Task<StoreInventory?> GetByStoreAndProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == storeId && si.ProductId == productId, cancellationToken);
    }

    public async Task<StoreInventory?> GetByStoreAndProductNoTrackingAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreInventories
            .AsNoTracking()
            .FirstOrDefaultAsync(si => si.StoreId == storeId && si.ProductId == productId, cancellationToken);
    }

    public async Task<List<StoreInventory>> GetLowStockAsync(Guid? storeId, int threshold, CancellationToken cancellationToken = default)
    {
        var query = _context.StoreInventories
            .AsNoTracking()
            .Where(si => si.Stock <= threshold);

        if (storeId.HasValue)
            query = query.Where(si => si.StoreId == storeId.Value);

        return await query
            .OrderBy(si => si.Stock)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<StoreInventory>> GetByStoreProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default)
    {
        return await _context.StoreInventories
            .AsNoTracking()
            .Where(si => si.StoreId == storeId && productIds.Contains(si.ProductId))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<StoreInventory>> GetStockForProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
            return [];

        return await _context.StoreInventories
            .AsNoTracking()
            .Where(si => si.StoreId == storeId && productIds.Contains(si.ProductId))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<StoreInventory>> GetByStoreAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreInventories
            .AsNoTracking()
            .Where(si => si.StoreId == storeId)
            .OrderBy(si => si.ProductId)
            .ToListAsync(cancellationToken);
    }

    public virtual async Task<bool> TryDeductStockAtomicallyAsync(Guid storeId, Guid productId, decimal quantity, CancellationToken cancellationToken = default)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        var newRowVersion = Guid.NewGuid().ToByteArray();
        var affected = await _context.StoreInventories
            .Where(si => si.StoreId == storeId && si.ProductId == productId && si.Stock >= quantity)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(si => si.Stock, si => si.Stock - quantity)
                    .SetProperty(si => si.UpdatedAt, si => DateTime.UtcNow)
                    .SetProperty(si => si.RowVersion, _ => newRowVersion),
                cancellationToken);

        return affected == 1;
    }

    public virtual async Task<bool> TryRestoreStockAtomicallyAsync(Guid storeId, Guid productId, decimal quantity, CancellationToken cancellationToken = default)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        var newRowVersion = Guid.NewGuid().ToByteArray();
        var affected = await _context.StoreInventories
            .Where(si => si.StoreId == storeId && si.ProductId == productId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(si => si.Stock, si => si.Stock + quantity)
                    .SetProperty(si => si.UpdatedAt, si => DateTime.UtcNow)
                    .SetProperty(si => si.RowVersion, _ => newRowVersion),
                cancellationToken);

        return affected == 1;
    }

    public virtual async Task<bool> TrySetStockAtomicallyAsync(Guid storeId, Guid productId, decimal stock, int minStock, byte[] expectedRowVersion, CancellationToken cancellationToken = default)
    {
        var newRowVersion = Guid.NewGuid().ToByteArray();
        var affected = await _context.StoreInventories
            .Where(si => si.StoreId == storeId && si.ProductId == productId && si.RowVersion == expectedRowVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(si => si.Stock, stock)
                    .SetProperty(si => si.MinStock, minStock)
                    .SetProperty(si => si.UpdatedAt, si => DateTime.UtcNow)
                    .SetProperty(si => si.RowVersion, _ => newRowVersion),
                cancellationToken);

        return affected == 1;
    }
}
