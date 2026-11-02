using ArggonStores.Api.Services;
using ArggonStores.Application.Orders;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>#1089 P3: multi-replica advisory lease skip / release paths.</summary>
public class MercadoPagoReconcileSweepLockTests
{
    private static MercadoPagoOrderReconcileService Create(
        IServiceScopeFactory scopeFactory,
        IMercadoPagoReconcileSweepLock sweepLock,
        CapturingLogger<MercadoPagoOrderReconcileService> logger)
    {
        var options = new Mock<IOptionsMonitor<ReconcileOptions>>();
        options.Setup(o => o.CurrentValue).Returns(new ReconcileOptions { Enabled = true, PeriodMinutes = 15 });
        return new MercadoPagoOrderReconcileService(
            scopeFactory,
            options.Object,
            logger,
            sweepLock);
    }

    [Fact]
    public async Task SweepAsync_WhenLeaseNotAcquired_SkipsWithoutCreatingScopes()
    {
        var sweepLock = new Mock<IMercadoPagoReconcileSweepLock>();
        sweepLock.Setup(l => l.TryAcquireAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IAsyncDisposable?)null);

        var scopeFactory = new Mock<IServiceScopeFactory>(MockBehavior.Strict);
        var logger = new CapturingLogger<MercadoPagoOrderReconcileService>();

        await Create(scopeFactory.Object, sweepLock.Object, logger)
            .SweepAsync(CancellationToken.None);

        scopeFactory.Verify(f => f.CreateScope(), Times.Never);
        Assert.Contains(
            logger.Entries,
            e => e.Message.Contains("skipped", StringComparison.Ordinal)
                && e.Message.Contains("advisory lease", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SweepAsync_WhenLeaseAcquired_DisposesLeaseEvenOnFailure()
    {
        var lease = new Mock<IAsyncDisposable>();
        lease.Setup(l => l.DisposeAsync()).Returns(ValueTask.CompletedTask);

        var sweepLock = new Mock<IMercadoPagoReconcileSweepLock>();
        sweepLock.Setup(l => l.TryAcquireAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(lease.Object);

        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope())
            .Throws(new InvalidOperationException("boom-after-lease"));

        var logger = new CapturingLogger<MercadoPagoOrderReconcileService>();

        await Create(scopeFactory.Object, sweepLock.Object, logger)
            .SweepAsync(CancellationToken.None);

        lease.Verify(l => l.DisposeAsync(), Times.Once);
        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Error
                && e.Message.Contains("failed", StringComparison.OrdinalIgnoreCase));
    }
}
