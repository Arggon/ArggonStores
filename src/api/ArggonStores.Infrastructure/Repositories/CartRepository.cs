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

    public async Task AnonymizeCustomerCartsAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        await _context.EcommerceCarts
            .Where(c => c.CustomerId == customerId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.CustomerId, (Guid?)null)
                .SetProperty(c => c.CustomerEmail, (string?)null)
                .SetProperty(c => c.UpdatedAt, now), cancellationToken);
    }

    public async Task<List<EcommerceCart>> GetByCustomerForExportAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceCarts
            .AsNoTracking()
            .Include(c => c.Items)
            .Where(c => c.CustomerId == customerId)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryUpdateWithVersionAsync(
        Guid cartId,
        uint expectedVersion,
        decimal subTotal,
        decimal taxTotal,
        decimal total,
        string? customerEmail,
        DateTime updatedAt,
        CancellationToken cancellationToken = default)
    {
        var affected = await _context.EcommerceCarts
            .Where(c => c.Id == cartId && c.Version == expectedVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(c => c.SubTotal, subTotal)
                    .SetProperty(c => c.TaxTotal, taxTotal)
                    .SetProperty(c => c.Total, total)
                    .SetProperty(c => c.CustomerEmail, customerEmail)
                    .SetProperty(c => c.UpdatedAt, updatedAt),
                cancellationToken);

        return affected == 1;
    }
}
