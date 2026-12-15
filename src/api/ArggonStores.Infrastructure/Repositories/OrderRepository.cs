using ArggonStores.Application.Common;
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

    public async Task<bool> TryConsumeStockReservationAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var affected = await _context.EcommerceOrders
            .Where(o => o.Id == orderId && o.StockReserved)
            .ExecuteUpdateAsync(setters => setters.SetProperty(o => o.StockReserved, false), cancellationToken);

        return affected == 1;
    }

    public void AddPaymentTransaction(PaymentTransaction paymentTransaction)
    {
        _context.PaymentTransactions.Add(paymentTransaction);
    }

    public void AddAttentionHistory(OrderAttentionHistory entry)
    {
        _context.OrderAttentionHistory.Add(entry);
    }

    public async Task<List<(OrderAttentionHistory Entry, string? ResolvedByName)>> GetAttentionHistoryAsync(Guid orderId, Guid storeId, int limit, CancellationToken cancellationToken = default)
    {
        var rows = await (
            from h in _context.OrderAttentionHistory.AsNoTracking()
            where h.OrderId == orderId && h.StoreId == storeId
            join u in _context.Users on h.ResolvedBy equals (Guid?)u.Id into users
            from u in users.DefaultIfEmpty()
            orderby h.CreatedAt descending, h.Event descending
            select new { Entry = h, Name = u == null ? null : u.FullName })
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.Entry, (string?)r.Name)).ToList();
    }

    public async Task<bool> TryClaimStockRestoreAsync(Guid orderId, DateTime now, CancellationToken cancellationToken = default)
    {
        var affected = await _context.EcommerceOrders
            .Where(o => o.Id == orderId && o.StockRestoredAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(o => o.StockRestoredAt, now), cancellationToken);

        return affected == 1;
    }

    public virtual async Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        var statuses = await _context.Database
            .SqlQuery<int>($"SELECT \"Status\" AS \"Value\" FROM \"EcommerceOrders\" WHERE \"Id\" = {orderId} AND \"StoreId\" = {storeId} FOR UPDATE")
            .ToListAsync(cancellationToken);

        return statuses.Count == 0 ? null : (EcommerceOrderStatus)statuses[0];
    }

    public virtual Task<EcommerceOrderStatus?> LockStatusForUpdateInStoreAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
        => LockStatusForUpdateAsync(orderId, storeId, cancellationToken);

    public async Task<List<(Guid OrderId, Guid StoreId)>> GetExpiredStockReservationsAsync(DateTime cardCutoffUtc, DateTime cashCutoffUtc, int limit, CancellationToken cancellationToken = default)
    {
        var rows = await _context.EcommerceOrders
            .AsNoTracking()
            .Where(o => o.StockReserved && o.Status == EcommerceOrderStatus.PendingPayment)
            .Where(o => (o.PaymentMethod == PaymentMethod.Cash && o.CreatedAt < cashCutoffUtc)
                || (o.PaymentMethod != PaymentMethod.Cash && o.CreatedAt < cardCutoffUtc))
            .OrderBy(o => o.CreatedAt)
            .Select(o => new { o.Id, o.StoreId })
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.Id, r.StoreId)).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListPendingCardOrderIdsForReconcileAsync(
        Guid storeId,
        DateTime minCreatedAtUtc,
        DateTime maxCreatedAtUtc,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return Array.Empty<Guid>();
        }

        return await _context.EcommerceOrders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId)
            .Where(o => o.Status == EcommerceOrderStatus.PendingPayment)
            .Where(o => o.PaymentMethod == PaymentMethod.Card)
            .Where(o => o.CreatedAt >= minCreatedAtUtc && o.CreatedAt <= maxCreatedAtUtc)
            .OrderBy(o => o.CreatedAt)
            .Select(o => o.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<EcommerceOrder?> GetByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderToken == token, cancellationToken);
    }

    public async Task<Guid?> FindStoreIdByOrderTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        return await _context.EcommerceOrders
            .AsNoTracking()
            .Where(o => o.OrderToken == token)
            .Select(o => (Guid?)o.StoreId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(List<EcommerceOrder> Items, int TotalCount)> GetOrdersPaginatedAsync(
        string? status, int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var query = _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .AsSplitQuery()
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(o => o.StoreId == storeId.Value);

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<EcommerceOrderStatus>(status, true, out var parsedStatus))
            query = query.Where(o => o.Status == parsedStatus);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(Pagination.Normalize(page, pageSize).PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(List<EcommerceOrder> Items, int TotalCount)> GetByCustomerPaginatedAsync(
        Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.EcommerceOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(Pagination.Normalize(page, pageSize).PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<List<EcommerceOrder>> GetByCustomerForExportAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<EcommerceOrder?> GetByIdForWithdrawalAsync(
        Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    public async Task<EcommerceOrder?> GetByIdForGuestExportAsync(
        Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    public async Task<EcommerceOrder?> GetByIdForGuestAnonymizationAsync(
        Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    public async Task<List<EcommerceOrder>> GetByCustomerForAnonymizationAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .Where(o => o.CustomerId == customerId)
            .ToListAsync(cancellationToken);
    }

    public async Task<EcommerceOrder?> GetByCustomerAndIdAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId, cancellationToken);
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

    public async Task<EcommerceOrder?> GetWithItemsAndTransactionsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.EcommerceOrders
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .AsSingleQuery()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public async Task<(List<EcommerceOrder> Items, int TotalCount)> GetNeedsAttentionPaginatedAsync(
        int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var query = NeedsAttentionQuery(storeId);
        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .AsSplitQuery()
            .OrderByDescending(o => o.AttentionRaisedAt)
            .ThenByDescending(o => o.CreatedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(Pagination.Normalize(page, pageSize).PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<int> CountNeedsAttentionAsync(Guid? storeId, CancellationToken cancellationToken = default) =>
        NeedsAttentionQuery(storeId).CountAsync(cancellationToken);

    private IQueryable<EcommerceOrder> NeedsAttentionQuery(Guid? storeId)
    {
        var query = _context.EcommerceOrders
            .AsNoTracking()
            .Where(o => o.AttentionReason != OrderAttentionReason.None && o.AttentionResolvedAt == null);

        if (storeId.HasValue)
            query = query.Where(o => o.StoreId == storeId.Value);

        return query;
    }
}
