using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IPaymentTransactionRepository : IRepository<PaymentTransaction>
{
    Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);
}
