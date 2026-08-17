using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface ICashShiftRepository : IRepository<CashShift>
{
    Task<CashShift?> GetOpenShiftByCashierAsync(Guid cashierId, CancellationToken cancellationToken = default);
    Task<List<CashShift>> GetShiftsByStoreAsync(Guid storeId, int page, int pageSize, Guid? cashierId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default);
    Task<int> GetShiftCountByStoreAsync(Guid storeId, Guid? cashierId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default);
    Task<CashShift?> GetBySaleReferenceAsync(Guid saleId, CancellationToken cancellationToken = default);
}
