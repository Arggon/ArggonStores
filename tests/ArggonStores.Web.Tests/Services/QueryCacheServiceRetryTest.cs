using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;






public class QueryCacheServiceRetryTest
{
    private static QueryCacheService CreateService() =>
        new(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);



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
        Assert.Equal(3, calls);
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
        Assert.Equal(3, calls);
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
        Assert.Equal(3, calls);
    }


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
