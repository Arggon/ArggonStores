using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class OrderRepository : Repository<EcommerceOrder>, IOrderRepository
{
    public OrderRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<List<EcommerceOrder>> GetByCustomerForExportAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);

            var orders = await _context.EcommerceOrders
                .Include(o => o.Items)
                .Include(o => o.PaymentTransactions)
                .AsSplitQuery()
                .Where(o => o.CustomerId == customerId)
                .OrderByDescending(o => o.CreatedAt)
                .ToListAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return orders;
        });
    }
}
