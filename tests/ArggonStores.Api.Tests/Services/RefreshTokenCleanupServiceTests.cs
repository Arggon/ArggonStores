using ArggonStores.Api.Services;
using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Tests.Services;

public class RefreshTokenCleanupServiceTests
{
    private static (RefreshTokenCleanupService Service, Mock<IRefreshTokenRepository> Repository, Mock<IUnitOfWork> UnitOfWork) CreateService(
        TimeSpan initialDelay,
        TimeSpan period)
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

        var scope = new Mock<IServiceScope>();
        scope.Setup(s => s.ServiceProvider).Returns(serviceProvider.Object);

        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Returns(scope.Object);

        var logger = Mock.Of<ILogger<RefreshTokenCleanupService>>();

        var service = new RefreshTokenCleanupService(scopeFactory.Object, logger, initialDelay, period);
        return (service, repository, unitOfWork);
    }

    [Fact]
    public async Task ExecuteAsync_BeforeInitialDelayElapses_DoesNotPrune()
    {
        var (service, repository, _) = CreateService(
            initialDelay: TimeSpan.FromSeconds(30),
            period: TimeSpan.FromHours(24));

        using var cts = new CancellationTokenSource();
        await service.StartAsync(cts.Token);
        try
        {
            await Task.Delay(200);

            repository.Verify(
                r => r.PruneExpiredAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }
        finally
        {
            cts.Cancel();
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task ExecuteAsync_FailingCycle_ContinuesScheduleAndPrunesAgain()
    {
        var (service, repository, unitOfWork) = CreateService(
            initialDelay: TimeSpan.FromMilliseconds(10),
            period: TimeSpan.FromMilliseconds(50));

        var calls = 0;
        repository
            .Setup(r => r.PruneExpiredAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new InvalidOperationException("boom");
                }

                return 0;
            });

        await service.StartAsync(CancellationToken.None);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (calls < 2 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }

            Assert.True(calls >= 2, "schedule did not run a second cycle after a failing one");
            unitOfWork.Verify(
                u => u.SaveChangesAsync(It.IsAny<CancellationToken>()),
                Times.AtLeastOnce);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
