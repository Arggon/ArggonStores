using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IWithdrawalRequestRepository : IRepository<OrderWithdrawalRequest>
{
    /// <summary>Store-scoped lookup (merchant inbox); tenant filter + explicit store filter.</summary>
    Task<OrderWithdrawalRequest?> GetByIdForStoreAsync(Guid storeId, Guid id, CancellationToken cancellationToken = default);

    /// <summary>The open request of an order, if any (one active request per order).</summary>
    Task<OrderWithdrawalRequest?> GetOpenByOrderAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Latest request of the order (tracked) — public claim-code status lookup.</summary>
    Task<OrderWithdrawalRequest?> GetLatestByOrderAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken = default);

    Task<bool> ClaimCodeExistsAsync(Guid storeId, string claimCode, CancellationToken cancellationToken = default);

    Task<List<OrderWithdrawalRequest>> ListForStoreAsync(Guid storeId, CancellationToken cancellationToken = default);
}
