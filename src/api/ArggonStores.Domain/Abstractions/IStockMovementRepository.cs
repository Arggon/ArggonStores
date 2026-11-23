using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStockMovementRepository : IRepository<StockMovement>
{
    Task<List<StockMovement>> GetRecentForStoreAsync(Guid storeId, int count, CancellationToken cancellationToken = default);







    Task<int> AssignUserToReservationMovementsAsync(Guid? storeId, string? orderToken, Guid userId, CancellationToken cancellationToken = default);
}
