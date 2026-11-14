using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface IOrderRepository : IRepository<EcommerceOrder>
{
    /// <summary>
    /// Full-row read by order token under the current tenant. Prefer
    /// <see cref="FindStoreIdByOrderTokenAsync"/> for the only platform select (#1038 L5).
    /// </summary>
    Task<EcommerceOrder?> GetByTokenAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Narrow cross-store lookup: equality on <see cref="EcommerceOrder.OrderToken"/> (the stored
    /// token column, not a hash) → owning <see cref="EcommerceOrder.StoreId"/> only
    /// (ADR-0008 / #1006 S2). Call under <c>RunAsPlatform</c>; do all further work under
    /// <c>RunAs(storeId)</c>.
    /// </summary>
    Task<Guid?> FindStoreIdByOrderTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<(List<EcommerceOrder> Items, int TotalCount)> GetOrdersPaginatedAsync(string? status, int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetWithTransactionsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tracked order with Items and PaymentTransactions loaded in a single query (#758).</summary>
    Task<EcommerceOrder?> GetWithItemsAndTransactionsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Orders with an active attention flag (reason set, not resolved), newest raised first,
    /// scoped to <paramref name="storeId"/> when given (#758).
    /// </summary>
    Task<(List<EcommerceOrder> Items, int TotalCount)> GetNeedsAttentionPaginatedAsync(int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);

    /// <summary>Count of orders with an active attention flag, scoped like the list (#758).</summary>
    Task<int> CountNeedsAttentionAsync(Guid? storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically clears <see cref="EcommerceOrder.StockReserved"/> (guarded UPDATE ... WHERE
    /// StockReserved). Returns true for exactly one caller per reservation; that caller owns
    /// the reserved stock (Paid keeps it, a release restores it).
    /// </summary>
    Task<bool> TryConsumeStockReservationAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Primary stock-restore guard (#759, Data): <c>UPDATE "EcommerceOrders" SET
    /// "StockRestoredAt" = now WHERE "Id" = @id AND "StockRestoredAt" IS NULL</c>. Returns
    /// true for exactly one caller per order; only that caller restores stock, in the same
    /// transaction as the stock writes.
    /// </summary>
    /// <summary>Tracks a new PaymentTransaction row for insert (#759: one row per MP payment id).</summary>
    void AddPaymentTransaction(PaymentTransaction paymentTransaction);

    /// <summary>Tracks a new append-only attention history row for insert (#783). There is no update or delete.</summary>
    void AddAttentionHistory(OrderAttentionHistory entry);

    /// <summary>
    /// The order's attention history, newest first and capped at <paramref name="limit"/> rows,
    /// with the resolver's full name, scoped to <paramref name="storeId"/> (#783). Uses
    /// IX_OrderAttentionHistory_OrderId_CreatedAt.
    /// </summary>
    Task<List<(OrderAttentionHistory Entry, string? ResolvedByName)>> GetAttentionHistoryAsync(Guid orderId, Guid storeId, int limit, CancellationToken cancellationToken = default);

    Task<bool> TryClaimStockRestoreAsync(Guid orderId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the order row (<c>SELECT … FOR UPDATE</c>) inside the caller's transaction
    /// and returns its committed status, or null when the order does not exist <b>or</b>
    /// does not belong to <paramref name="storeId"/>. The store predicate is part of the
    /// raw SQL so EF query filters cannot be bypassed (#1035 / ADR-0008).
    /// Serializes concurrent paid transitions (Security P2-1, #746).
    /// </summary>
    Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Alias of <see cref="LockStatusForUpdateAsync"/> (kept for call-site clarity on
    /// staff paths that already named the store explicitly, e.g. attention resolve #790).
    /// </summary>
    Task<EcommerceOrderStatus?> LockStatusForUpdateInStoreAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>Pending orders still holding a reservation that were created before their cutoff.</summary>
    Task<List<(Guid OrderId, Guid StoreId)>> GetExpiredStockReservationsAsync(DateTime cardCutoffUtc, DateTime cashCutoffUtc, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// #748 reconcile: PendingPayment Card orders in [minCreatedAt, maxCreatedAt], oldest first,
    /// capped by <paramref name="take"/>. Caller must be under <c>RunAs(storeId)</c>; also filters
    /// <c>StoreId == storeId</c> explicitly (ADR-0008 belt and suspenders).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPendingCardOrderIdsForReconcileAsync(
        Guid storeId,
        DateTime minCreatedAtUtc,
        DateTime maxCreatedAtUtc,
        int take,
        CancellationToken cancellationToken = default);
    Task<(List<EcommerceOrder> Items, int TotalCount)> GetByCustomerPaginatedAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every order of the customer with its items, read-only, for the shopper data export
    /// (#742). Ordered newest first.
    /// </summary>
    Task<List<EcommerceOrder>> GetByCustomerForExportAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tracked orders of the customer for account-deletion anonymization (#742). Mutating
    /// the returned entities is persisted by the caller's unit of work.
    /// </summary>
    Task<List<EcommerceOrder>> GetByCustomerForAnonymizationAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tenant-filter-free lookup by order id for the anonymous buyer withdrawal flow
    /// (#749 MVP). Ownership is proven by the buyer email, not by a tenant scope; the
    /// caller must scope writes with <c>RunAs(order.StoreId)</c>.
    /// </summary>
    Task<EcommerceOrder?> GetByIdForWithdrawalAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetByCustomerAndIdAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);
}
