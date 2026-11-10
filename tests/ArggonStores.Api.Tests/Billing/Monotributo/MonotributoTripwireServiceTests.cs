using ArggonStores.Api.Services;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoTripwireServiceTests
{
    [Fact]
    public async Task SweepAsync_WhenFlagOff_DoesNotCallTracker()
    {
        var tracker = new Mock<IMonotributoTripwireTracker>(MockBehavior.Strict);
        var tenant = new Mock<ITenantContext>(MockBehavior.Strict);
        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new BillingOptions { MonotributoTripwireEnabled = false }));
        services.AddSingleton(tracker.Object);
        services.AddSingleton(tenant.Object);
        await using var sp = services.BuildServiceProvider();
        var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();

        var sut = new MonotributoTripwireService(scopeFactory, NullLogger<MonotributoTripwireService>.Instance);
        await sut.SweepAsync(CancellationToken.None);
        tracker.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SweepAsync_WhenFlagOn_RunsAsPlatformAndCallsTracker()
    {
        var tracker = new Mock<IMonotributoTripwireTracker>(MockBehavior.Strict);
        tracker.Setup(t => t.SweepAsync(It.IsAny<CancellationToken>())).ReturnsAsync(2);
        var tenant = new Mock<ITenantContext>(MockBehavior.Strict);
        tenant.Setup(t => t.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
            .Returns(Mock.Of<IDisposable>());

        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new BillingOptions { MonotributoTripwireEnabled = true }));
        services.AddSingleton(tracker.Object);
        services.AddSingleton(tenant.Object);
        await using var sp = services.BuildServiceProvider();

        var sut = new MonotributoTripwireService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MonotributoTripwireService>.Instance);
        await sut.SweepAsync(CancellationToken.None);
        tracker.Verify(t => t.SweepAsync(It.IsAny<CancellationToken>()), Times.Once);
        tenant.Verify(t => t.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason), Times.Once);
    }
}
