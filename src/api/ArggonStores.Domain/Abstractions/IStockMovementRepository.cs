using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStockMovementRepository : IRepository<StockMovement>
{
    Task<List<StockMovement>> GetRecentForStoreAsync(Guid storeId, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// #757: stamps the user who marked a reserved order Paid onto its placement
    /// ("Order {token} reserved") outbound rows, which are written anonymously at
    /// checkout and are the only outbound rows the order keeps. Only rows with no
    /// user yet are touched. Returns the number of rows updated.
    /// </summary>
    Task<int> AssignUserToReservationMovementsAsync(Guid? storeId, string? orderToken, Guid userId, CancellationToken cancellationToken = default);
}
