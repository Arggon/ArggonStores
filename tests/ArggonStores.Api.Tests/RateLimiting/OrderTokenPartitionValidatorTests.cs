using System.Data.Common;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.RateLimiting;

/// <summary>
/// Pins the token-partition validator's cache behavior (task-issue-39): the
/// partition function runs BEFORE the rate limiter decides, so an uncached
/// negative result lets invalid-token floods cost one PostgreSQL query per
/// request. Both outcomes are cached — positives for 5 minutes, negatives for
/// a short TTL — so a repeated token costs ONE query per TTL window. Queries
/// are counted with a <see cref="DbCommandInterceptor"/> against the class's
/// isolated PostgreSQL database.
/// <para>
/// Determinism (task-remaining-timing-apitests): the validator's
/// <see cref="IMemoryCache"/> is built with <see cref="MemoryCacheOptions.Clock"/>
/// bound to a <see cref="FakeTimeProvider"/>, so TTL expiry is driven by
/// <see cref="FakeTimeProvider.Advance"/> — no wall-clock sleep. The production
/// cache keeps its default system clock.
/// </para>
/// </summary>
public class OrderTokenPartitionValidatorTests : IClassFixture<PostgreSqlDatabaseFixture<OrderTokenPartitionValidatorTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("AAAA2006-0000-4000-8000-000000000001");
    private static readonly Guid OrderId = Guid.Parse("CCCC2006-0000-4000-8000-000000000002");
    private const string ValidToken = "order-token-validator-valid";

    private readonly PostgreSqlDatabaseFixture<OrderTokenPartitionValidatorTests> _fixture;
    private readonly CountingCommandInterceptor _interceptor = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private ServiceProvider _services = null!;

    public OrderTokenPartitionValidatorTests(PostgreSqlDatabaseFixture<OrderTokenPartitionValidatorTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using (var context = _fixture.CreateContext())
        {
            var now = DateTime.UtcNow;
            await context.Stores.AddAsync(
                new Store(StoreId, "Validator Store", "1 Validator Ave", null, null, null, null, null, null, "order-token-validator", now));
            await context.EcommerceOrders.AddAsync(
                new EcommerceOrder(
                    OrderId,
                    StoreId,
                    Guid.NewGuid(),
                    ValidToken,
                    "Validator Customer",
                    "validator@test.com",
                    null,
                    FulfillmentMethod.Delivery,
                    "1 Main St",
                    null,
                    "Springfield",
                    null,
                    null,
                    null,
                    100m,
                    10m,
                    110m,
                    now));
            await context.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        // Options-only PosDbContext ctor is internal (Architect Major); tests have
        // InternalsVisibleTo — construct explicitly so this cache harness need not
        // wire ITenantContext / logging.
        var dbOptions = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .AddInterceptors(_interceptor)
            .Options;
        services.AddSingleton(dbOptions);
        // Options-only PosDbContext still bypasses the filter (null tenant); register a
        // real TenantContext so the validator's RunAsPlatform scope can elevate.
        services.AddScoped<ITenantContext>(_ => new TenantContext(NullLogger<TenantContext>.Instance));
        services.AddScoped(_ => new PosDbContext(dbOptions));
        _services = services.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
    }

    [Fact]
    public void RepeatedInvalidToken_QueriesDatabaseOnce()
    {
        var (validator, context) = CreateValidator();

        for (var i = 0; i < 5; i++)
        {
            Assert.Null(validator.TryGetValidatedOrderToken(context, "garbage-token"));
        }

        Assert.Equal(1, _interceptor.QueryCount);
    }

    [Fact]
    public void NegativeCacheExpires_AfterShortTtl_QueriesAgain()
    {
        var (validator, context) = CreateValidator();

        Assert.Null(validator.TryGetValidatedOrderToken(context, "expiring-garbage-token"));
        Assert.Equal(1, _interceptor.QueryCount);

        // Once the negative TTL elapses the next garbage-token request re-queries
        // instead of trusting the cached miss forever. The clock is the cache's
        // own (MemoryCacheOptions.Clock), so advancing it expires the entry
        // deterministically — no wall-clock sleep.
        _clock.Advance(OrderTokenPartitionValidator.NegativeCacheDuration + TimeSpan.FromMilliseconds(300));

        Assert.Null(validator.TryGetValidatedOrderToken(context, "expiring-garbage-token"));
        Assert.Equal(2, _interceptor.QueryCount);
    }

    [Fact]
    public void RepeatedValidToken_QueriesDatabaseOnce()
    {
        var (validator, context) = CreateValidator();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(ValidToken, validator.TryGetValidatedOrderToken(context, ValidToken));
        }

        Assert.Equal(1, _interceptor.QueryCount);
    }

    [Fact]
    public void MissingBlankOrOversizedToken_NeverQueriesDatabase()
    {
        var (validator, context) = CreateValidator();

        Assert.Null(validator.TryGetValidatedOrderToken(context, null));
        Assert.Null(validator.TryGetValidatedOrderToken(context, "   "));
        Assert.Null(validator.TryGetValidatedOrderToken(context, new string('x', 129)));

        Assert.Equal(0, _interceptor.QueryCount);
    }

    private (OrderTokenPartitionValidator Validator, HttpContext Context) CreateValidator()
    {
        var validator = new OrderTokenPartitionValidator(new MemoryCache(new MemoryCacheOptions
        {
            Clock = new FakeTimeClock(_clock)
        }));
        var context = new DefaultHttpContext { RequestServices = _services };
        return (validator, context);
    }

    private sealed class CountingCommandInterceptor : DbCommandInterceptor
    {
        public int QueryCount { get; private set; }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            QueryCount++;
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            QueryCount++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
