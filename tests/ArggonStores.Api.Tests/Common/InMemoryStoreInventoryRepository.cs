using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Common;

/// <summary>
/// InMemory-compatible stand-in for <see cref="StoreInventoryRepository"/>:
/// the InMemory provider does not support <c>ExecuteUpdateAsync</c>, so atomic stock
/// operations fall back to a tracked read-modify-write persisted by the surrounding
/// <c>SaveChangesAsync</c>. Only use with <c>UseInMemoryDatabase</c> test factories.
/// </summary>
public sealed class InMemoryStoreInventoryRepository(PosDbContext context) : StoreInventoryRepository(context)
{
    public override async Task<bool> TryDeductStockAtomicallyAsync(Guid storeId, Guid productId, decimal quantity, CancellationToken cancellationToken = default)
    {
        var inventory = await context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == storeId && si.ProductId == productId, cancellationToken);

        if (inventory is null || inventory.Stock < quantity)
        {
            return false;
        }

        inventory.DeductStock(quantity);
        return true;
    }

    public override async Task<bool> TryRestoreStockAtomicallyAsync(Guid storeId, Guid productId, decimal quantity, CancellationToken cancellationToken = default)
    {
        var inventory = await context.StoreInventories
            .FirstOrDefaultAsync(si => si.StoreId == storeId && si.ProductId == productId, cancellationToken);

        if (inventory is null)
        {
            return false;
        }

        inventory.RestoreStock(quantity);
        return true;
    }
}
