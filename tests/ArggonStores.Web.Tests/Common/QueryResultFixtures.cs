namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Fixture helper for constructing <see cref="QueryResult{T}"/> in tests
/// (issue #25, coordinator addition). The positional constructor
/// <c>(data, isLoading, isError, error, isStale, totalPages, statusCode)</c> is
/// easy to misorder — during PR #142 a swapped isError/statusCode pair produced a
/// wrong-404 test failure. These named-intent factories pin the success/failure
/// shapes in one place; for exotic cases keep using named arguments on the
/// production constructor directly.
/// </summary>
public static class QueryResultFixtures
{
    /// <summary>A successful, non-loading, fresh result carrying <paramref name="data"/>.</summary>
    public static QueryResult<T> Success<T>(T? data, int totalPages = 0) =>
        new(data, isLoading: false, isError: false, error: null, isStale: false, totalPages, statusCode: null);

    /// <summary>A failed result: <see cref="QueryResult{T}.IsError"/> with
    /// <paramref name="error"/> and, for HTTP failures, the surfaceable
    /// <paramref name="statusCode"/> (e.g. 404 → storefront not-found state).</summary>
    public static QueryResult<T> Failure<T>(string error, int? statusCode = null) =>
        new(default, isLoading: false, isError: true, error: error, isStale: false, totalPages: 0, statusCode: statusCode);

    /// <summary>The initial loading state (no data yet, not stale).</summary>
    public static QueryResult<T> Loading<T>() =>
        new(default, isLoading: true, isError: false, error: null, isStale: false, totalPages: 0, statusCode: null);
}
