using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface IOrderRepository : IRepository<EcommerceOrder>
{
    Task<EcommerceOrder?> GetByTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<Guid?> FindStoreIdByOrderTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<(List<EcommerceOrder> Items, int TotalCount)> GetOrdersPaginatedAsync(string? status, int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetWithTransactionsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<EcommerceOrder?> GetWithItemsAndTransactionsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<(List<EcommerceOrder> Items, int TotalCount)> GetNeedsAttentionPaginatedAsync(int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);

    Task<int> CountNeedsAttentionAsync(Guid? storeId, CancellationToken cancellationToken = default);

    Task<bool> TryConsumeStockReservationAsync(Guid orderId, CancellationToken cancellationToken = default);

    void AddPaymentTransaction(PaymentTransaction paymentTransaction);

    void AddAttentionHistory(OrderAttentionHistory entry);

    Task<List<(OrderAttentionHistory Entry, string? ResolvedByName)>> GetAttentionHistoryAsync(Guid orderId, Guid storeId, int limit, CancellationToken cancellationToken = default);

    Task<bool> TryClaimStockRestoreAsync(Guid orderId, DateTime now, CancellationToken cancellationToken = default);

    Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);

    Task<EcommerceOrderStatus?> LockStatusForUpdateInStoreAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);

    Task<List<(Guid OrderId, Guid StoreId)>> GetExpiredStockReservationsAsync(DateTime cardCutoffUtc, DateTime cashCutoffUtc, int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> ListPendingCardOrderIdsForReconcileAsync(
        Guid storeId,
        DateTime minCreatedAtUtc,
        DateTime maxCreatedAtUtc,
        int take,
        CancellationToken cancellationToken = default);
    Task<(List<EcommerceOrder> Items, int TotalCount)> GetByCustomerPaginatedAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<List<EcommerceOrder>> GetByCustomerForExportAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<List<EcommerceOrder>> GetByCustomerForAnonymizationAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<EcommerceOrder?> GetByIdForWithdrawalAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetByIdForGuestExportAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetByIdForGuestAnonymizationAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetByCustomerAndIdAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);
}
