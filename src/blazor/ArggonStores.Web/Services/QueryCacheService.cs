using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;






public class QueryCacheService : IQueryCacheService
{
    private readonly IMemoryCache _cache;
    private readonly ILogger<QueryCacheService> _logger;
    private readonly Dictionary<string, CacheEntry> _metadata = new();


    private static readonly TimeSpan DefaultStaleTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultAbsoluteExpiration = TimeSpan.FromMinutes(5);
    private const int DefaultRetryCount = 3;
    private static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(1);

    public QueryCacheService(IMemoryCache cache, ILogger<QueryCacheService> logger)
    {
        _cache = cache;
        _logger = logger;
    }





    public async Task<QueryResult<T>> GetOrFetchAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= QueryOptions.Default;


        if (_cache.TryGetValue<CachedValue<T>>(key, out var cached))
        {
            var age = DateTime.UtcNow - cached!.FetchedAt;

            if (age < options.StaleTime)
            {

                if (options.RefetchInterval.HasValue)
                {
                    _ = RefreshInBackgroundAsync(key, fetchFn, options);
                }
                return QueryResult<T>.FromCache(cached.Value, isStale: false);
            }
            else
            {

                if (!options.RefetchInterval.HasValue || age < options.RefetchInterval.Value)
                {
                    _ = RefreshInBackgroundAsync(key, fetchFn, options);
                }
                return QueryResult<T>.FromCache(cached.Value, isStale: true);
            }
        }


        return await FetchAndCacheAsync(key, fetchFn, options, ct);
    }




    public async Task<QueryResult<T>> FetchAndCacheAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= QueryOptions.Default;

        var result = await ExecuteWithRetryAsync(fetchFn, options.RetryCount, options.RetryDelay, ct);

        if (result.Success)
        {
            var cachedValue = new CachedValue<T>(
                result.Data!,
                DateTime.UtcNow
            );
            _cache.Set(key, cachedValue, options.AbsoluteExpirationRelativeToNow ?? DefaultAbsoluteExpiration);
            _metadata[key] = new CacheEntry(key, DateTime.UtcNow);
        }

        return new QueryResult<T>(
            result.Data,
            false,
            !result.Success,
            result.Error,
            false,
            statusCode: result.StatusCode
        );
    }




    public async Task<QueryResult<T>> InvalidateAndFetchAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions? options = null,
        CancellationToken ct = default)
    {
        Remove(key);
        return await FetchAndCacheAsync(key, fetchFn, options, ct);
    }





    public void InvalidateByPrefix(string prefix)
    {
        var keysToRemove = _metadata.Keys.Where(k => k.StartsWith(prefix)).ToList();
        foreach (var key in keysToRemove)
        {
            Remove(key);
        }
    }




    public void Remove(string key)
    {
        _cache.Remove(key);
        _metadata.Remove(key);
    }





    public void ClearAll()
    {
        foreach (var key in _metadata.Keys.ToList())
        {
            Remove(key);
        }
    }




    public bool IsCached(string key) => _cache.TryGetValue(key, out _);

    private async Task RefreshInBackgroundAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions options)
    {
        try
        {
            await Task.Yield();
            var result = await ExecuteWithRetryAsync(fetchFn, options.RetryCount, options.RetryDelay, CancellationToken.None);
            if (result.Success && _metadata.ContainsKey(key))
            {
                _cache.Set(key, new CachedValue<T>(result.Data!, DateTime.UtcNow),
                    options.AbsoluteExpirationRelativeToNow ?? DefaultAbsoluteExpiration);
                _metadata[key] = new CacheEntry(key, DateTime.UtcNow);
            }
        }
        catch (Exception ex)
        {

            _logger.LogWarning(ex, "Background cache refresh failed for key {CacheKey}", key);
        }
    }

    private async Task<FetchResult<T>> ExecuteWithRetryAsync<T>(
        Func<Task<T>> fetchFn,
        int retryCount,
        TimeSpan retryDelay,
        CancellationToken ct)
    {
        int attempts = 0;
        Exception? lastError = null;
        int? lastStatusCode = null;

        while (attempts <= retryCount)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var data = await fetchFn();
                return new FetchResult<T>(data, true, null);
            }
            catch (OperationCanceledException)
            {

                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;



                if (ex is ApiException apiEx)
                {
                    lastStatusCode = apiEx.StatusCode;






                    if (IsDeterministicClientError(apiEx.StatusCode))
                    {
                        return new FetchResult<T>(default, false, ex.Message, apiEx.StatusCode);
                    }
                }
                else
                {
                    lastStatusCode = null;
                }
                attempts++;
                if (attempts <= retryCount)
                {
                    await Task.Delay(retryDelay * attempts, ct);
                }
            }
        }

        return new FetchResult<T>(default, false, lastError?.Message ?? "Unknown error", lastStatusCode);
    }


    private static bool IsDeterministicClientError(int statusCode) =>
        statusCode is 400 or 401 or 403 or 404 or 429;

    private class CacheEntry
    {
        public string Key { get; }
        public DateTime CachedAt { get; }

        public CacheEntry(string key, DateTime cachedAt)
        {
            Key = key;
            CachedAt = cachedAt;
        }
    }

    private class CachedValue<T>(T value, DateTime fetchedAt)
    {
        public T Value { get; } = value;
        public DateTime FetchedAt { get; } = fetchedAt;
    }




    private struct FetchResult<T>
    {
        public T? Data { get; init; }
        public bool Success { get; init; }
        public string? Error { get; init; }
        public int? StatusCode { get; init; }

        public FetchResult(T? data, bool success, string? error, int? statusCode = null)
        {
            Data = data;
            Success = success;
            Error = error;
            StatusCode = statusCode;
        }
    }
}




public class QueryOptions
{
    public TimeSpan StaleTime { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan? RefetchInterval { get; init; }
    public int RetryCount { get; init; } = 3;
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan? AbsoluteExpirationRelativeToNow { get; init; }




    public static readonly QueryOptions Default = new();
}




public class QueryResult<T>
{
    public T? Data { get; init; }
    public bool IsLoading { get; init; }
    public bool IsError { get; init; }
    public string? Error { get; init; }
    public bool IsStale { get; init; }
    public int TotalPages { get; init; }










    public int? StatusCode { get; init; }

    public QueryResult(T? data, bool isLoading, bool isError, string? error, bool isStale, int totalPages = 0, int? statusCode = null)
    {
        Data = data;
        IsLoading = isLoading;
        IsError = isError;
        Error = error;
        IsStale = isStale;
        TotalPages = totalPages;
        StatusCode = statusCode;
    }

    public static QueryResult<T> FromCache(T data, bool isStale)
        => new(data, isLoading: false, isError: false, error: null, isStale: isStale);

    public static QueryResult<T> Loading()
        => new(default, isLoading: true, isError: false, error: null, isStale: false);

    public static QueryResult<T> FromError(string error)
        => new(default, isLoading: false, isError: true, error: error, isStale: false);
}
