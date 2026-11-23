using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IPaymentTransactionRepository : IRepository<PaymentTransaction>
{





    Task<PaymentTransaction?> GetByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);






    Task<List<PaymentTransaction>> ListByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);
}
