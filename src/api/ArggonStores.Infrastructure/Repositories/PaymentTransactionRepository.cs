using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class PaymentTransactionRepository : Repository<PaymentTransaction>, IPaymentTransactionRepository
{
    public PaymentTransactionRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        return await ScopedByStore(orderId, storeId)
            // #759: an order can carry several rows (one per MP payment id); the
            // preference row is the oldest one.
            .OrderBy(pt => pt.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        return await ScopedByStore(orderId, storeId)
            .OrderBy(pt => pt.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// #1036: PaymentTransaction has no StoreId column; scope through the parent order
    /// so a direct DbSet query cannot return another store's provider references.
    /// </summary>
    private IQueryable<PaymentTransaction> ScopedByStore(Guid orderId, Guid storeId) =>
        _context.PaymentTransactions
            .Where(pt => pt.EcommerceOrderId == orderId && pt.Order.StoreId == storeId);
}
