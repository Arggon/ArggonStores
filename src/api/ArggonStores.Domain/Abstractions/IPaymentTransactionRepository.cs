using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IPaymentTransactionRepository : IRepository<PaymentTransaction>
{
    /// <summary>
    /// Oldest payment row for the order when it belongs to <paramref name="storeId"/>;
    /// null otherwise. Enforced by ambient <c>ITenantScoped</c> filter plus an explicit
    /// <c>PaymentTransaction.StoreId</c> predicate (ADR-0008 S4 / #1036 second check).
    /// </summary>
    Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// All of the order's rows (#759: one per MP payment id), oldest first, tracked —
    /// only when the row's <c>StoreId</c> equals <paramref name="storeId"/> (ADR-0008
    /// S4 second check beside the ambient tenant filter).
    /// </summary>
    Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);
}
