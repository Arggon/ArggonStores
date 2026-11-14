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

    // Virtual so the real-Postgres race test can commit a cancel just before the lock.
    public virtual async Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        // Tenant predicate inside the FOR UPDATE (#1035 / #790 P3-1): another store's row
        // is never locked. Raw SqlQuery ignores EF HasQueryFilter, so StoreId must be here.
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

        // Status=PendingPayment (1), PaymentMethod Card — matches IX_EcommerceOrders_StoreId_CreatedAt_PendingCard.
        // OrderBy(CreatedAt)+Take(budget): never load all eligible then stop after N MP calls (#748 AC).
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

    /// <summary>
    /// Full-row token read under the current tenant filter. Callers that need a
    /// cross-store resolve must use <see cref="FindStoreIdByOrderTokenAsync"/> under
    /// <c>RunAsPlatform</c>, then <c>RunAs(storeId)</c> before this method - do not add new
    /// platform callers of <c>GetByTokenAsync</c> (#1038 Reviewer L5).
    /// </summary>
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
        // Filtered, ordered and paged in the database (server-side pagination spec).
        // Store identity is resolved separately via IStoreRepository (no Store navigation
        // exists on EcommerceOrder, keeping the mapped model unchanged).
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
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<EcommerceOrder?> GetByIdForWithdrawalAsync(
        Guid orderId, CancellationToken cancellationToken = default)
    {
        // Anonymous buyer flow: the order id alone is not proof of ownership; the caller
        // compares the buyer email. IgnoreQueryFilters because the request carries no
        // store scope before the order is resolved.
        return await _context.EcommerceOrders
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    public async Task<List<EcommerceOrder>> GetByCustomerForAnonymizationAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        // Tracked on purpose: the account-deletion path mutates each order and relies on
        // the caller's unit of work to persist the anonymization.
        return await _context.EcommerceOrders
            .Where(o => o.CustomerId == customerId)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Single customer-scoped order fetch with its items (order detail +
    /// pay-now, spec-customer-order-detail-pay-145): the customer filter runs in
    /// the query so an id that belongs to anyone else is indistinguishable from
    /// an unknown id (no existence leak).
    /// </summary>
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
        // Single SQL statement (AsSingleQuery): #758 AC, the order is reloaded with one
        // query inside the transaction delegate.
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
