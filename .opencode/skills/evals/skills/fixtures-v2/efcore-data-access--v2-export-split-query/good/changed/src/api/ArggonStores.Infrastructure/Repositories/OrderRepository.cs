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

    public async Task<List<CustomerOrderExportRow>> GetByCustomerForExportAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

            var rows = await _context.EcommerceOrders
                .Where(o => o.CustomerId == customerId)
                .OrderByDescending(o => o.CreatedAt)
                .Select(o => new CustomerOrderExportRow(
                    o.Id,
                    o.CreatedAt,
                    o.Status,
                    o.SubTotal,
                    o.TaxTotal,
                    o.Total,
                    o.Items.Select(i => new CustomerOrderExportItemRow(i.ProductName, i.Quantity, i.UnitPrice)).ToList(),
                    o.PaymentTransactions.Select(p => new CustomerOrderExportPaymentRow(p.Method, p.Amount, p.Status)).ToList()))
                .ToListAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return rows;
        });
    }
}
