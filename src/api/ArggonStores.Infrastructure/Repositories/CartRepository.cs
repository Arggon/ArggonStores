using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class CartRepository : Repository<EcommerceCart>, ICartRepository
{
    public CartRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<EcommerceCart?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceCarts
            .AsNoTracking()
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<EcommerceCart?> GetWithItemsTrackingAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceCarts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<List<EcommerceCart>> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceCarts
            .AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .ToListAsync(cancellationToken);
    }

    public void RemoveItems(IEnumerable<EcommerceCartItem> items)
    {
        _context.EcommerceCartItems.RemoveRange(items);
    }

    public async Task AddItemsAsync(IEnumerable<EcommerceCartItem> items, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _context.EcommerceCartItems.AddRangeAsync(items, cancellationToken);
    }
}
