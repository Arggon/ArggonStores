using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StockMovementRepository : Repository<StockMovement>, IStockMovementRepository
{
    public StockMovementRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<int> AssignUserToReservationMovementsAsync(Guid? storeId, string? orderToken, Guid userId, CancellationToken cancellationToken = default)
    {
        var note = $"Order {orderToken} reserved";
        return await _context.StockMovements
            .Where(sm => sm.StoreId == storeId
                && sm.Type == MovementType.Outbound
                && sm.Notes == note
                && sm.UserId == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(sm => sm.UserId, (Guid?)userId), cancellationToken);
    }
}
