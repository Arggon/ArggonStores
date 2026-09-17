using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// In-memory query cache service for Blazor WASM.
/// Provides stale-while-revalidate, automatic retry, and cache invalidation
/// providing stale-while-revalidate caching.
/// </summary>
public class QueryCacheService : IQueryCacheService
{
    private readonly IMemoryCache _cache;
    private readonly ILogger<QueryCacheService> _logger;
    private readonly Dictionary<string, CacheEntry> _metadata = new();

    // Default stale times by resource type
    private static readonly TimeSpan DefaultStaleTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultAbsoluteExpiration = TimeSpan.FromMinutes(5);
    private const int DefaultRetryCount = 3;
    private static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(1);

    public QueryCacheService(IMemoryCache cache, ILogger<QueryCacheService> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    /// <summary>
    /// Get a cached value or fetch + cache it. Provides stale-while-revalidate:
    /// returns cached data immediately while fetching fresh data in the background.
    /// </summary>
    public async Task<QueryResult<T>> GetOrFetchAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= QueryOptions.Default;

        // Try to get cached value
        if (_cache.TryGetValue<CachedValue<T>>(key, out var cached))
        {
            var age = DateTime.UtcNow - cached!.FetchedAt;

            if (age < options.StaleTime)
            {
                // Fresh enough — return cached, optionally refresh in background
                if (options.RefetchInterval.HasValue)
                {
                    _ = RefreshInBackgroundAsync(key, fetchFn, options);
                }
                return QueryResult<T>.FromCache(cached.Value, isStale: false);
            }
            else
            {
                // Stale — return cached but trigger refresh if within interval
                if (!options.RefetchInterval.HasValue || age < options.RefetchInterval.Value)
                {
                    _ = RefreshInBackgroundAsync(key, fetchFn, options);
                }
                return QueryResult<T>.FromCache(cached.Value, isStale: true);
            }
        }

        // Nothing cached — fetch synchronously
        return await FetchAndCacheAsync(key, fetchFn, options, ct);
    }

    /// <summary>
    /// Fetch data and store in cache. Blocks until data is available.
    /// </summary>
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

    /// <summary>
    /// Force-refresh: ignores cache and fetches fresh data.
    /// </summary>
    public async Task<QueryResult<T>> InvalidateAndFetchAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions? options = null,
        CancellationToken ct = default)
    {
        Remove(key);
        return await FetchAndCacheAsync(key, fetchFn, options, ct);
    }

    /// <summary>
    /// Invalidate cache entries matching the given key prefix.
    /// For prefix-based cache invalidation.
    /// </summary>
    public void InvalidateByPrefix(string prefix)
    {
        var keysToRemove = _metadata.Keys.Where(k => k.StartsWith(prefix)).ToList();
        foreach (var key in keysToRemove)
        {
            Remove(key);
        }
    }

    /// <summary>
    /// Remove a specific cache entry.
    /// </summary>
    public void Remove(string key)
    {
        _cache.Remove(key);
        _metadata.Remove(key);
    }

    /// <summary>
    /// Remove every cached entry. Used on auth transitions so one user's
    /// store-scoped data can never leak into another user's session.
    /// </summary>
    public void ClearAll()
    {
        foreach (var key in _metadata.Keys.ToList())
        {
            Remove(key);
        }
    }

    /// <summary>
    /// Check if a key is currently cached.
    /// </summary>
    public bool IsCached(string key) => _cache.TryGetValue(key, out _);

    private async Task RefreshInBackgroundAsync<T>(
        string key,
        Func<Task<T>> fetchFn,
        QueryOptions options)
    {
        try
        {
            await Task.Yield(); // Yield to avoid blocking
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
            // Caller still has cached data, but surface the failure in logs.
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
                // Cancelled fetch: never retry, never cache.
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                // StatusCode reflects the LAST failed attempt: set for ApiException,
                // reset to null otherwise, so a stale HTTP status (e.g. an early 404
                // followed by a non-HTTP failure) is never reported as the last try.
                if (ex is ApiException apiEx)
                {
                    lastStatusCode = apiEx.StatusCode;
                    // Deterministic 4xx will not change on retry: retrying a 404 just
                    // multiplies doomed requests (and backoff) — e.g. an unknown
                    // storefront pays 3x requests + ~3s before rendering not-found —
                    // and a 429 retry hits inside the same limiter window. Surface
                    // QueryResult{IsError, StatusCode} on the first failure. Only
                    // transient statuses (5xx) and network errors are retried.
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
                    await Task.Delay(retryDelay * attempts, ct); // Exponential backoff
                }
            }
        }

        return new FetchResult<T>(default, false, lastError?.Message ?? "Unknown error", lastStatusCode);
    }

    // Deterministic 4xx: retrying cannot change the outcome (task-issue-8).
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

    // Private transport between the retry loop and the cache/failure mapping.
    // StatusCode carries the HTTP status of the last failed attempt when that
    // failure was an HTTP error (ApiException); null for non-HTTP failures.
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

/// <summary>
/// Configuration options for query caching.
/// </summary>
public class QueryOptions
{
    public TimeSpan StaleTime { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan? RefetchInterval { get; init; }
    public int RetryCount { get; init; } = 3;
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan? AbsoluteExpirationRelativeToNow { get; init; }

    // Shared default instance. Safe to share across calls because QueryOptions
    // properties are init-only (compiler-enforced immutability) and
    // QueryCacheService only reads them.
    public static readonly QueryOptions Default = new();
}

/// <summary>
/// Result of a cached query operation.
/// </summary>
public class QueryResult<T>
{
    public T? Data { get; init; }
    public bool IsLoading { get; init; }
    public bool IsError { get; init; }
    public string? Error { get; init; }
    public bool IsStale { get; init; }
    public int TotalPages { get; init; }

    /// <summary>
    /// HTTP status of the last failed fetch attempt when that failure was an HTTP
    /// error (ApiException); null for non-HTTP failures and for successes. With
    /// retries exhausted the status is the final attempt's; deterministic 4xx
    /// (400/401/403/404/429) surface it on the first attempt without retrying.
    /// Lets callers distinguish contract failures (e.g. 404 → storefront
    /// not-found state) from transient ones without the query cache re-throwing
    /// past its retry loop.
    /// </summary>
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
