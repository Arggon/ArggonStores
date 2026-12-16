using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IWithdrawalRequestRepository : IRepository<OrderWithdrawalRequest>
{
    Task<OrderWithdrawalRequest?> GetByIdForStoreAsync(Guid storeId, Guid id, CancellationToken cancellationToken = default);

    Task<OrderWithdrawalRequest?> GetOpenByOrderAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken = default);

    Task<OrderWithdrawalRequest?> GetLatestByOrderAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken = default);

    Task<bool> ClaimCodeExistsAsync(Guid storeId, string claimCode, CancellationToken cancellationToken = default);

    Task<List<OrderWithdrawalRequest>> ListForStoreAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task<List<OrderWithdrawalRequest>> GetByCustomerForExportAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<List<OrderWithdrawalRequest>> GetByCustomerForAnonymizationAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<List<OrderWithdrawalRequest>> GetByOrderForExportAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<List<OrderWithdrawalRequest>> GetByOrderForAnonymizationAsync(Guid orderId, CancellationToken cancellationToken = default);
}
