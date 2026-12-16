using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IDataTransferConsentRepository
{
    void Add(DataTransferConsent consent);

    Task<List<DataTransferConsent>> ListByCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<int> RemoveForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<List<DataTransferConsent>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<int> RemoveForOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
}
