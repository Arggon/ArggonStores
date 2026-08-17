using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface ICashTransactionRepository : IRepository<CashTransaction>
{
    Task<List<CashTransaction>> GetByShiftAsync(Guid cashShiftId, CancellationToken cancellationToken = default);
    Task<List<CashTransaction>> GetByShiftAndTypeAsync(Guid cashShiftId, CashTransactionType type, CancellationToken cancellationToken = default);
    Task<List<CashTransaction>> GetByReferenceAsync(string referenceType, Guid referenceId, CancellationToken cancellationToken = default);
}
