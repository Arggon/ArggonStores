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

    public async Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(pt => pt.EcommerceOrderId == orderId)
            // #759: an order can carry several rows (one per MP payment id); the
            // preference row is the oldest one.
            .OrderBy(pt => pt.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.PaymentTransactions
            .Where(pt => pt.EcommerceOrderId == orderId)
            .OrderBy(pt => pt.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
