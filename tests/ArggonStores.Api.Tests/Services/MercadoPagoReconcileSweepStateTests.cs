using ArggonStores.Api.Services;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ArggonStores.Tests.Services;

public sealed class MercadoPagoReconcileSweepStateTests
    : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoReconcileSweepStateTests>>, IAsyncLifetime
{
    private static readonly Guid FirstStoreId = Guid.Parse("13000000-0000-0000-0000-000000000001");
    private static readonly Guid SecondStoreId = Guid.Parse("13000000-0000-0000-0000-000000000002");
    private static readonly DateTime FirstSweepEndsAt = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<MercadoPagoReconcileSweepStateTests> _fixture;
    private readonly FakeTimeProvider _clock = new(FirstSweepEndsAt);
    private readonly Mock<IMercadoPagoOrderReconciler> _reconciler = new();
    private readonly CapturingLogger<MercadoPagoOrderReconcileService> _logger = new();

    public MercadoPagoReconcileSweepStateTests(
        PostgreSqlDatabaseFixture<MercadoPagoReconcileSweepStateTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await context.Database.ExecuteSqlRawAsync("""DELETE FROM "MercadoPagoReconcileStates";""");
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(
            FirstStoreId, "Drifting Store", "1 Flag St", null, null, null, null, null, null, "sweep-state-130-a", now));
        context.Stores.Add(new Store(
            SecondStoreId, "Reconciling Store", "2 Flag St", null, null, null, null, null, null, "sweep-state-130-b", now));
        context.StoreSettings.Add(EnabledSettings(FirstStoreId));
        context.StoreSettings.Add(EnabledSettings(SecondStoreId));
        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SweepAsync_WhenCandidatesFailAndNoneIsReconciled_RecordsAnEndWithNoProgress()
    {
        var store = new MercadoPagoReconcileStateStore(_fixture.CreateContext());
        using var provider = CreateProvider(store);
        var service = CreateService(provider, new NullLease());
        ReconcilerReturns(FirstStoreId, scanned: 3, paid: 0, mpErrors: 1);
        ReconcilerReturns(SecondStoreId, scanned: 2, paid: 0);

        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(
            new MercadoPagoReconcileState(FirstSweepEndsAt, null, 1),
            await store.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SweepAsync_WhenCandidatesFailNothing_RecordsAnEndWithProgress()
    {
        var store = new MercadoPagoReconcileStateStore(_fixture.CreateContext());
        using var provider = CreateProvider(store);
        var service = CreateService(provider, new NullLease());
        ReconcilerReturns(FirstStoreId, scanned: 3, paid: 0);
        ReconcilerReturns(SecondStoreId, scanned: 2, paid: 0);

        await service.SweepAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(15));
        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(
            new MercadoPagoReconcileState(FirstSweepEndsAt.AddMinutes(15), null, 0),
            await store.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SweepAsync_WhenASweepFails_RecordsTheFailureTimeAndNoEnd()
    {
        var store = new MercadoPagoReconcileStateStore(_fixture.CreateContext());
        using var provider = CreateProvider(store);
        var service = CreateService(provider, new NullLease());
        _reconciler.Setup(r => r.ReconcileStoreAsync(
                It.IsAny<Guid>(), It.IsAny<ReconcileOptions>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("mp down"));

        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(
            new MercadoPagoReconcileState(null, FirstSweepEndsAt, 0),
            await store.ReadAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SweepAsync_WhenTheStateCannotBeRecorded_LogsItAndReturns(bool sweepFails)
    {
        var store = new Mock<IMercadoPagoReconcileStateStore>(MockBehavior.Strict);
        using var provider = CreateProvider(store.Object);
        var service = CreateService(provider, new NullLease());
        if (sweepFails)
        {
            _reconciler.Setup(r => r.ReconcileStoreAsync(
                    It.IsAny<Guid>(), It.IsAny<ReconcileOptions>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("mp down"));
            store.Setup(s => s.RecordErrorAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("state down"));
        }
        else
        {
            ReconcilerReturns(FirstStoreId, scanned: 1, paid: 1);
            ReconcilerReturns(SecondStoreId, scanned: 1, paid: 1);
            store.Setup(s => s.RecordOkAsync(It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("state down"));
        }

        await service.SweepAsync(CancellationToken.None);

        Assert.Contains(
            _logger.Entries,
            e => e.Level == LogLevel.Error
                && e.Message.Contains("could not record its state", StringComparison.Ordinal)
                && e.Exception is InvalidOperationException { Message: "state down" });
    }

    [Fact]
    public async Task SweepAsync_WhenAnotherReplicaHoldsTheLease_RecordsNothing()
    {
        var store = new Mock<IMercadoPagoReconcileStateStore>(MockBehavior.Strict);
        using var provider = CreateProvider(store.Object);
        var service = CreateService(provider, lease: null);

        await service.SweepAsync(CancellationToken.None);

        Assert.Contains(
            _logger.Entries,
            e => e.Message.Contains("skipped", StringComparison.Ordinal)
                && e.Message.Contains("advisory lease", StringComparison.Ordinal));
        Assert.DoesNotContain(_logger.Entries, e => e.Level == LogLevel.Error);
    }

    private ServiceProvider CreateProvider(IMercadoPagoReconcileStateStore store)
    {
        var services = new ServiceCollection();
        services.AddScoped<ITenantContext>(_ => new TenantContext(NullLogger<TenantContext>.Instance));
        services.AddScoped(sp => _fixture.CreateContext(sp.GetRequiredService<ITenantContext>()));
        services.AddScoped(_ => _reconciler.Object);
        services.AddScoped(_ => store);
        return services.BuildServiceProvider();
    }

    private MercadoPagoOrderReconcileService CreateService(IServiceProvider provider, IAsyncDisposable? lease)
    {
        var sweepLock = new Mock<IMercadoPagoReconcileSweepLock>();
        sweepLock.Setup(l => l.TryAcquireAsync(It.IsAny<CancellationToken>())).ReturnsAsync(lease);
        var options = new Mock<IOptionsMonitor<ReconcileOptions>>();
        options.Setup(o => o.CurrentValue).Returns(new ReconcileOptions { Enabled = true, PeriodMinutes = 15 });
        return new MercadoPagoOrderReconcileService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options.Object,
            _logger,
            sweepLock.Object,
            _clock);
    }

    private void ReconcilerReturns(Guid storeId, int scanned, int paid, int mpErrors = 0) =>
        _reconciler.Setup(r => r.ReconcileStoreAsync(
                storeId, It.IsAny<ReconcileOptions>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoOrderReconcileStoreResult
            {
                OrdersScanned = scanned,
                Paid = paid,
                MpErrors = mpErrors
            });

    private static StoreSettings EnabledSettings(Guid storeId)
    {
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: "encrypted-token",
            publicKey: "APP_USR-public-key",
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);
        return settings;
    }

    private sealed class NullLease : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
