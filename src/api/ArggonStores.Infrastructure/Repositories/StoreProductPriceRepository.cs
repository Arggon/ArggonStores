using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreProductPriceRepository : Repository<StoreProductPrice>, IStoreProductPriceRepository
{
    public StoreProductPriceRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<StoreProductPrice?> GetByStoreAndProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProductPrices
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId, cancellationToken);
    }

    public async Task<List<ProductPriceHistory>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.ProductPriceHistories
            .AsNoTracking()
            .Where(ph => ph.StoreId == storeId && ph.ProductId == productId)
            .OrderByDescending(ph => ph.ChangedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<StoreProductPrice>> GetPricesForProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProductPrices
            .AsNoTracking()
            .Where(sp => sp.StoreId == storeId && productIds.Contains(sp.ProductId))
            .ToListAsync(cancellationToken);
    }

    public async Task AddPriceHistoryAsync(ProductPriceHistory history, CancellationToken cancellationToken = default)
    {
        await _context.ProductPriceHistories.AddAsync(history, cancellationToken);
    }
}
