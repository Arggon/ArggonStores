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

    public async Task<List<StockMovement>> GetRecentForStoreAsync(Guid storeId, int count, CancellationToken cancellationToken = default)
    {
        return await _context.StockMovements
            .AsNoTracking()
            .Where(sm => sm.StoreId == storeId)
            .Include(sm => sm.Product)
            .OrderByDescending(sm => sm.CreatedAt)
            .Take(count)
            .ToListAsync(cancellationToken);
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
