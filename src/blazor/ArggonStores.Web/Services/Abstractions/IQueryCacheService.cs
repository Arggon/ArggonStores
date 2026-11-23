namespace ArggonStores.Web.Services.Abstractions;





public interface IQueryCacheService
{




    Task<QueryResult<T>> GetOrFetchAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);

    Task<QueryResult<T>> FetchAndCacheAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);

    Task<QueryResult<T>> InvalidateAndFetchAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);

    void InvalidateByPrefix(string prefix);

    void Remove(string key);

    void ClearAll();

    bool IsCached(string key);
}
