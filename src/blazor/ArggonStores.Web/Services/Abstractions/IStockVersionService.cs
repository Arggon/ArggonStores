namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for the current store stock version used to scope stock-bearing
/// query cache keys. A version change makes previously cached stock reads
/// unreachable, forcing the next read to refetch fresh data.
/// </summary>
public interface IStockVersionService
{
    /// <summary>Gets the current stock version for the store, or "0" when unavailable.</summary>
    Task<string> GetAsync(Guid? storeId, CancellationToken ct = default);

    /// <summary>Removes the cached stock version so the next read refetches it.</summary>
    void Invalidate(Guid? storeId);
}
