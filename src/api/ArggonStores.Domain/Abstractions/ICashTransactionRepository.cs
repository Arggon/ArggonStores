using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ICashTransactionRepository : IRepository<CashTransaction>
{
    Task<List<CashTransaction>> GetByShiftAsync(Guid cashShiftId, CancellationToken cancellationToken = default);
}
