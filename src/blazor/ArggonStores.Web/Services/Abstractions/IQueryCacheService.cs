namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for stale-while-revalidate query caching with configurable staleness,
/// background refresh, and automatic retry on failure.
/// </summary>
public interface IQueryCacheService
{
    /// <summary>
    /// Returns the cached value if fresh; returns stale data immediately and refetches in the background if stale;
    /// or fetches and caches if no entry exists. A cancelled fetch is not cached and does not retry.
    /// </summary>
    Task<QueryResult<T>> GetOrFetchAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);
    /// <summary>Fetches fresh data, caches it, and returns the result — bypassing any existing cached entry.</summary>
    Task<QueryResult<T>> FetchAndCacheAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);
    /// <summary>Invalidates the cached entry, then fetches fresh data and re-caches it.</summary>
    Task<QueryResult<T>> InvalidateAndFetchAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);
    /// <summary>Invalidates all cached entries whose keys start with the specified prefix.</summary>
    void InvalidateByPrefix(string prefix);
    /// <summary>Removes a single cached entry by its exact key.</summary>
    void Remove(string key);
    /// <summary>Removes all cached entries.</summary>
    void ClearAll();
    /// <summary>Returns <c>true</c> if a cached entry exists for the specified key (including stale entries).</summary>
    bool IsCached(string key);
}
