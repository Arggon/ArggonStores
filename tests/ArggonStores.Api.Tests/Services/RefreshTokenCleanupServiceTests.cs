using ArggonStores.Api.Services;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Pins the refresh-token cleanup schedule. Determinism
/// (task-remaining-timing-apitests): the service's delay/period run on an
/// injected <see cref="FakeTimeProvider"/> (production resolves
/// <see cref="TimeProvider.System"/> from DI), so the schedule is driven by
/// <see cref="FakeTimeProvider.Advance"/> — no wall-clock sleeps or polling.
/// </summary>
public class RefreshTokenCleanupServiceTests
{
    private static (TestableRefreshTokenCleanupService Service, Mock<IRefreshTokenRepository> Repository, Mock<IUnitOfWork> UnitOfWork) CreateService(
        TimeSpan initialDelay,
        TimeSpan period,
        FakeTimeProvider timeProvider)
    {
        var repository = new Mock<IRefreshTokenRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(p => p.GetService(typeof(IRefreshTokenRepository)))
            .Returns(repository.Object);
        serviceProvider
            .Setup(p => p.GetService(typeof(IUnitOfWork)))
            .Returns(unitOfWork.Object);
        serviceProvider
            .Setup(p => p.GetService(typeof(ITenantContext)))
            .Returns(new TenantContext(NullLogger<TenantContext>.Instance));

        var scope = new Mock<IServiceScope>();
        scope.Setup(s => s.ServiceProvider).Returns(serviceProvider.Object);

        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Returns(scope.Object);

        var logger = Mock.Of<ILogger<RefreshTokenCleanupService>>();

        var service = new TestableRefreshTokenCleanupService(scopeFactory.Object, logger, initialDelay, period, timeProvider);
        return (service, repository, unitOfWork);
    }

    [Fact]
    public async Task ExecuteAsync_BeforeInitialDelayElapses_DoesNotPrune()
    {
        var timeProvider = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var (service, repository, _) = CreateService(
            initialDelay: TimeSpan.FromSeconds(30),
            period: TimeSpan.FromHours(24),
            timeProvider);

        using var cts = new CancellationTokenSource();
        var runner = service.RunScheduleAsync(cts.Token);
        try
        {
            // RunScheduleAsync parks ExecuteAsync in the initial delay before it
            // returns, so advancing just under the delay cannot prune — on the
            // fake clock the delay cannot complete without another Advance.
            timeProvider.Advance(TimeSpan.FromSeconds(29));

            repository.Verify(
                r => r.PruneExpiredAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }
        finally
        {
            cts.Cancel();
            await runner;
        }
    }

    [Fact]
    public async Task ExecuteAsync_FailingCycle_ContinuesScheduleAndPrunesAgain()
    {
        var timeProvider = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var (service, repository, unitOfWork) = CreateService(
            initialDelay: TimeSpan.FromMilliseconds(10),
            period: TimeSpan.FromMilliseconds(50),
            timeProvider);

        var calls = 0;
        var firstCycleRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repository
            .Setup(r => r.PruneExpiredAsync(It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                calls++;
                if (calls == 1)
                {
                    firstCycleRan.TrySetResult();
                    throw new InvalidOperationException("boom");
                }
            })
            .ReturnsAsync(0);

        // The second cycle's completion is signaled by the SaveChangesAsync that
        // only a successful cycle reaches, so the awaits below are deterministic:
        // they release exactly when the schedule ran a cycle after the failing
        // one (the 5 s timeouts are hang guards, not behavioral races).
        var secondCycleCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => secondCycleCompleted.TrySetResult())
            .ReturnsAsync(0);

        using var cts = new CancellationTokenSource();
        var runner = service.RunScheduleAsync(cts.Token);
        try
        {
            // First cycle: the initial delay elapses, PruneExpiredAsync throws,
            // the service catches and stays on schedule.
            timeProvider.Advance(TimeSpan.FromMilliseconds(10));
            await firstCycleRan.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Second cycle: the periodic timer's next tick runs a clean cycle.
            timeProvider.Advance(TimeSpan.FromMilliseconds(50));
            await secondCycleCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(2, calls);
            unitOfWork.Verify(
                u => u.SaveChangesAsync(It.IsAny<CancellationToken>()),
                Times.AtLeastOnce);
        }
        finally
        {
            cts.Cancel();
            await runner;
        }
    }

    /// <summary>
    /// Exposes <see cref="RefreshTokenCleanupService.ExecuteAsync"/> so the test
    /// can run the schedule synchronously up to its first park. Going through
    /// <see cref="BackgroundService.StartAsync"/> would wrap it in
    /// <see cref="Task.Run"/>, and the schedule's first timer registration could
    /// then race the test's first <see cref="FakeTimeProvider.Advance"/>.
    /// </summary>
    private sealed class TestableRefreshTokenCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<RefreshTokenCleanupService> logger,
        TimeSpan? initialDelay,
        TimeSpan? period,
        TimeProvider timeProvider) : RefreshTokenCleanupService(scopeFactory, logger, initialDelay, period, timeProvider)
    {
        public Task RunScheduleAsync(CancellationToken stoppingToken) => ExecuteAsync(stoppingToken);
    }
}
