using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class OrderRepository : Repository<EcommerceOrder>, IOrderRepository
{
    public OrderRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<EcommerceOrder?> GetByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderToken == token, cancellationToken);
    }

    public async Task<(List<EcommerceOrder> Items, int TotalCount)> GetOrdersPaginatedAsync(
        string? status, int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var query = _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(o => o.StoreId == storeId.Value);

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<EcommerceOrderStatus>(status, true, out var parsedStatus))
            query = query.Where(o => o.Status == parsedStatus);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<EcommerceOrder?> GetWithTransactionsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .Include(o => o.PaymentTransactions)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public async Task<EcommerceOrder?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }
}
