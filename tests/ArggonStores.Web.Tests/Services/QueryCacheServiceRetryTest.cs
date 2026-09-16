using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

// task-issue-8: QueryCacheService.ExecuteWithRetryAsync must not retry
// deterministic 4xx (400/401/403/404/429) — the first failure surfaces
// QueryResult{IsError, StatusCode} immediately — while 5xx and network errors
// keep the full retry budget. StatusCode must reflect the LAST failed attempt:
// reset to null when a failed attempt is not an ApiException.
public class QueryCacheServiceRetryTest
{
    private static QueryCacheService CreateService() =>
        new(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);

    // Sub-second retry delay so 5xx/network tests exercise the full retry budget
    // without 1s/2s real backoff.
    private static readonly QueryOptions FastRetry = new()
    {
        RetryCount = 2,
        RetryDelay = TimeSpan.FromMilliseconds(10),
    };

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(429)]
    public async Task Deterministic4xx_IsNotRetried_SurfacesStatusCodeOnFirstAttempt(int statusCode)
    {
        var service = CreateService();
        var calls = 0;

        var result = await service.FetchAndCacheAsync<int>(
            $"key-{statusCode}",
            () =>
            {
                calls++;
                throw new ApiException(statusCode, "body", "message");
            },
            FastRetry);

        Assert.True(result.IsError);
        Assert.Equal(statusCode, result.StatusCode);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ServerError5xx_IsRetried_FullBudget()
    {
        var service = CreateService();
        var calls = 0;

        var result = await service.FetchAndCacheAsync<int>(
            "key-500",
            () =>
            {
                calls++;
                throw new ApiException(500, "body", "message");
            },
            FastRetry);

        Assert.True(result.IsError);
        Assert.Equal(500, result.StatusCode);
        Assert.Equal(3, calls); // initial attempt + 2 retries
    }

    [Fact]
    public async Task NetworkError_IsRetried_FullBudget()
    {
        var service = CreateService();
        var calls = 0;

        var result = await service.FetchAndCacheAsync<int>(
            "key-network",
            () =>
            {
                calls++;
                throw new HttpRequestException("connection refused");
            },
            FastRetry);

        Assert.True(result.IsError);
        Assert.Equal(3, calls); // initial attempt + 2 retries
    }

    [Fact]
    public async Task TransientThenSuccess_IsRetried_AndCaches()
    {
        var service = CreateService();
        var calls = 0;

        var result = await service.FetchAndCacheAsync<int>(
            "key-flaky",
            () =>
            {
                calls++;
                if (calls < 2)
                {
                    throw new ApiException(503, "body", "message");
                }
                return Task.FromResult(42);
            },
            FastRetry);

        Assert.False(result.IsError);
        Assert.Equal(42, result.Data);
        Assert.Equal(2, calls);
    }

    // Mixed failures: an early ApiException(500) followed by a non-HTTP failure.
    // StatusCode must reflect the LAST attempt (null), not persist the stale 500.
    // (A deterministic 4xx short-circuits, so a retriable 5xx exercises the reset.)
    [Fact]
    public async Task MixedFailures_HttpThenNonHttp_StatusCodeResetsToNull()
    {
        var service = CreateService();
        var calls = 0;

        var result = await service.FetchAndCacheAsync<int>(
            "key-mixed",
            () =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new ApiException(500, "body", "message");
                }
                throw new HttpRequestException("connection refused");
            },
            FastRetry);

        Assert.True(result.IsError);
        Assert.Null(result.StatusCode);
        Assert.Equal(3, calls); // full retry budget (the 500 and network errors retry)
    }

    // Non-HTTP failure first, HTTP failure last: the status of the last attempt wins.
    [Fact]
    public async Task MixedFailures_NonHttpThenHttp_StatusCodeIsLastAttempt()
    {
        var service = CreateService();
        var calls = 0;

        var result = await service.FetchAndCacheAsync<int>(
            "key-mixed-2",
            () =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new HttpRequestException("connection refused");
                }
                throw new ApiException(404, "body", "message");
            },
            FastRetry);

        Assert.True(result.IsError);
        Assert.Equal(404, result.StatusCode);
        Assert.Equal(2, calls);
    }

    // Success clears any failed-attempt state: StatusCode stays null on success.
    [Fact]
    public async Task SuccessAfterNoFailures_StatusCodeIsNull()
    {
        var service = CreateService();

        var result = await service.FetchAndCacheAsync<int>("key-ok", () => Task.FromResult(7), FastRetry);

        Assert.False(result.IsError);
        Assert.Null(result.StatusCode);
        Assert.Equal(7, result.Data);
    }
}
