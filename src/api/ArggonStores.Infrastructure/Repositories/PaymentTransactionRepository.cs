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


            .OrderBy(pt => pt.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        return await ScopedByStore(orderId, storeId)
            .OrderBy(pt => pt.CreatedAt)
            .ToListAsync(cancellationToken);
    }






    private IQueryable<PaymentTransaction> ScopedByStore(Guid orderId, Guid storeId) =>
        _context.PaymentTransactions
            .Where(pt => pt.EcommerceOrderId == orderId && pt.StoreId == storeId);
}
