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

    public Task RemoveItems(IEnumerable<EcommerceCartItem> items, CancellationToken cancellationToken = default)
    {
        _context.EcommerceCartItems.RemoveRange(items);
        return Task.CompletedTask;
    }

    public Task AddItemsAsync(IEnumerable<EcommerceCartItem> items, CancellationToken cancellationToken = default)
    {
        _context.EcommerceCartItems.AddRange(items);
        return Task.CompletedTask;
    }
}
