using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IPaymentTransactionRepository : IRepository<PaymentTransaction>
{
    Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>All of the order's rows (#759: one per MP payment id), oldest first, tracked.</summary>
    Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);
}
