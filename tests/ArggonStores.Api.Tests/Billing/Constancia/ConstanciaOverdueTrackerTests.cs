using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Constancia;

public class ConstanciaOverdueTrackerTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    [Fact]
    public async Task Sweep_WhenPastDueAndPending_WritesAuditEvent_AndIsIdempotent()
    {
        var now = DateTime.Parse("2026-11-06T12:00:00Z").ToUniversalTime();
        var requested = now.AddHours(-73);
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "BAJA-OVERDUE-1",
            StoreName = "Test Store",
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
            RequestedAtUtc = requested,

            IssuedAtUtc = requested,
            DecidedAtUtc = requested,
        });
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-OVERDUE-1",
            requested, body, renderer.TemplateKey, requested);

        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constancias
            .Setup(r => r.ListOverduePendingAsync(now, null, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SubscriptionConstancia> { row });
        constancias
            .Setup(r => r.ListOverduePendingAsync(now, row.Id, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionConstancia>());
        constancias
            .Setup(r => r.FindByTramiteIdAsync("BAJA-OVERDUE-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(row);

        var deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.GetDerivedDeliveryStatusAsync(
                row.Id, StoreId, It.IsAny<CancellationToken>(), It.IsAny<string>()))
            .ReturnsAsync(SubscriptionConstancia.DeliveryStatusPending);

        var events = new List<StoreSubscriptionEvent>();
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        var cancelled = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        cancelled.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        cancelled.CancelByBaja(now.AddHours(-73));
        subs.Setup(s => s.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cancelled);
        subs.Setup(s => s.HasEventWithReasonAsync(
                SubId,
                StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h,
                "BAJA-OVERDUE-1",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => events.Any(e =>
                e.Reason == StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h
                && e.ProviderReference == "BAJA-OVERDUE-1"));
        subs.Setup(s => s.AddEventAsync(It.IsAny<StoreSubscriptionEvent>(), It.IsAny<CancellationToken>()))
            .Callback<StoreSubscriptionEvent, CancellationToken>((e, _) => events.Add(e))
            .Returns(Task.CompletedTask);

        var uow = new Mock<IUnitOfWork>(MockBehavior.Strict);
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((op, ct) => op(ct));
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var tenant = new FakeTenant();
        var tracker = new ConstanciaOverdueTracker(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            constancias.Object,
            deliveries.Object,
            subs.Object,
            uow.Object,
            tenant,
            new FakeTime(now),
            NullLogger<ConstanciaOverdueTracker>.Instance);

        var first = await tracker.SweepAsync();
        Assert.Equal(1, first);
        Assert.Single(events);
        Assert.Equal(StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h, events[0].Reason);
        Assert.Equal("BAJA-OVERDUE-1", events[0].ProviderReference);
        Assert.Equal(SubscriptionStatus.Cancelled, events[0].FromStatus);
        Assert.Equal(SubscriptionStatus.Cancelled, events[0].ToStatus);

        // List returns empty second time (repo excludes already-alerted) — zero again.
        var second = await tracker.SweepAsync();
        Assert.Equal(0, second);
        Assert.Single(events);
    }

    [Fact]
    public async Task Sweep_WhenSubscriptionsDisabled_NoOp()
    {
        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        var tracker = new ConstanciaOverdueTracker(
            Options.Create(new BillingOptions { SubscriptionsEnabled = false }),
            constancias.Object,
            Mock.Of<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionRepository>(MockBehavior.Strict),
            Mock.Of<IUnitOfWork>(MockBehavior.Strict),
            new FakeTenant(),
            TimeProvider.System,
            NullLogger<ConstanciaOverdueTracker>.Instance);

        Assert.Equal(0, await tracker.SweepAsync());
        constancias.VerifyNoOtherCalls();
    }


    [Fact]
    public async Task Sweep_SkipsDelivered_EvenWhenPastDue()
    {
        // Contract: ListOverduePendingAsync excludes Delivered; tracker must not alert.
        var now = DateTime.Parse("2026-11-06T12:00:00Z").ToUniversalTime();
        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constancias
            .Setup(r => r.ListOverduePendingAsync(now, null, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionConstancia>());

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        var tracker = new ConstanciaOverdueTracker(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            constancias.Object,
            Mock.Of<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict),
            subs.Object,
            Mock.Of<IUnitOfWork>(MockBehavior.Strict),
            new FakeTenant(),
            new FakeTime(now),
            NullLogger<ConstanciaOverdueTracker>.Instance);

        Assert.Equal(0, await tracker.SweepAsync());
        subs.VerifyNoOtherCalls();
    }

    private sealed class FakeTenant : ITenantContext
    {
        private Guid? _storeId;
        private bool _platform;

        public bool HasStore => _storeId is not null && !_platform;
        public bool IsPlatform => _platform;
        public Guid StoreId => _storeId ?? throw new InvalidOperationException("no store");

        public IDisposable RunAs(Guid storeId, string reason)
        {
            var prevStore = _storeId;
            var prevPlatform = _platform;
            _storeId = storeId;
            _platform = false;
            return new Restore(this, prevStore, prevPlatform);
        }

        public IDisposable RunAsPlatform(string reason)
        {
            var prevStore = _storeId;
            var prevPlatform = _platform;
            _storeId = null;
            _platform = true;
            return new Restore(this, prevStore, prevPlatform);
        }

        private sealed class Restore(FakeTenant owner, Guid? store, bool platform) : IDisposable
        {
            public void Dispose()
            {
                owner._storeId = store;
                owner._platform = platform;
            }
        }
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }
}
