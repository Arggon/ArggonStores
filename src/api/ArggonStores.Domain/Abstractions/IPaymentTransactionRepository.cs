using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IPaymentTransactionRepository : IRepository<PaymentTransaction>
{
    /// <summary>
    /// Oldest payment row for the order when it belongs to <paramref name="storeId"/>;
    /// null otherwise. Store is enforced via the order join because
    /// <c>PaymentTransaction</c> has no StoreId column yet (#1036 / ADR-0008 S4).
    /// </summary>
    Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// All of the order's rows (#759: one per MP payment id), oldest first, tracked —
    /// only when the order belongs to <paramref name="storeId"/>.
    /// </summary>
    Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);
}
