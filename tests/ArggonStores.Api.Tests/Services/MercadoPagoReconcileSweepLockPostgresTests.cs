using ArggonStores.Api.Services;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Services;

/// <summary>
/// #1089 / #1106 Reviewer M2 + Architect H2/H3: real Postgres mutual exclusion for the
/// reconcile sweep lease (Pooling=false session advisory lock).
/// </summary>
public class MercadoPagoReconcileSweepLockPostgresTests
    : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoReconcileSweepLockPostgresTests>>
{
    private readonly PostgreSqlDatabaseFixture<MercadoPagoReconcileSweepLockPostgresTests> _fixture;

    public MercadoPagoReconcileSweepLockPostgresTests(
        PostgreSqlDatabaseFixture<MercadoPagoReconcileSweepLockPostgresTests> fixture)
    {
        _fixture = fixture;
    }

    private PostgresMercadoPagoReconcileSweepLock CreateLock()
    {
        var services = new ServiceCollection();
        services.AddScoped<ITenantContext>(_ => new TenantContext(NullLogger<TenantContext>.Instance));
        services.AddDbContext<PosDbContext>(o => o.UseNpgsql(_fixture.ConnectionString));
        var sp = services.BuildServiceProvider();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
        return new PostgresMercadoPagoReconcileSweepLock(scopeFactory);
    }

    [Fact]
    public async Task TryAcquireAsync_TwoConcurrentRunners_OnlyOneWins()
    {
        var sweepLock = CreateLock();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<IAsyncDisposable?> RaceAsync()
        {
            await gate.Task;
            return await sweepLock.TryAcquireAsync(CancellationToken.None);
        }

        var t1 = RaceAsync();
        var t2 = RaceAsync();
        gate.SetResult();
        var results = await Task.WhenAll(t1, t2);

        var winners = results.Where(r => r is not null).ToList();
        var losers = results.Where(r => r is null).ToList();
        Assert.Single(winners);
        Assert.Single(losers);

        await winners[0]!.DisposeAsync();

        // After release, a third acquire must succeed.
        await using var third = await sweepLock.TryAcquireAsync(CancellationToken.None);
        Assert.NotNull(third);
    }

    [Fact]
    public async Task TryAcquireAsync_ExceptionAfterAcquire_ReleasesSoNextRunnerWins()
    {
        var sweepLock = CreateLock();

        // Mirror SweepAsync: await using / finally must release even when mid-sweep throws
        // (Architect H3).
        IAsyncDisposable? lease = null;
        try
        {
            lease = await sweepLock.TryAcquireAsync(CancellationToken.None);
            Assert.NotNull(lease);
            throw new InvalidOperationException("mid-sweep boom");
        }
        catch (InvalidOperationException ex)
        {
            Assert.Equal("mid-sweep boom", ex.Message);
        }
        finally
        {
            if (lease is not null)
            {
                await lease.DisposeAsync();
            }
        }

        await using var next = await sweepLock.TryAcquireAsync(CancellationToken.None);
        Assert.NotNull(next);

        // While next holds the lease, a concurrent acquire must lose.
        var blocked = await sweepLock.TryAcquireAsync(CancellationToken.None);
        Assert.Null(blocked);
    }

    [Fact]
    public async Task TryAcquireAsync_LeaseConnection_UsesPoolingFalse()
    {
        // Source pin: Pooling=false + Multiplexing=false stay on the lease builder.
        var path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "api", "ArggonStores.Api", "Services", "MercadoPagoReconcileSweepLock.cs"));
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("Pooling = false", text, StringComparison.Ordinal);
        Assert.Contains("Multiplexing = false", text, StringComparison.Ordinal);
        Assert.Contains("pg_try_advisory_lock", text, StringComparison.Ordinal);
        Assert.Contains("748_1089L", text, StringComparison.Ordinal);
    }
}
