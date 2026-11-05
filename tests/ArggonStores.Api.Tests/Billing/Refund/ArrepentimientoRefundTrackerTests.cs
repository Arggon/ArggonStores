using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Tests.Billing.Sandbox;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Refund;

public sealed class ArrepentimientoRefundTrackerTests
{
    [Fact]
    public async Task Sweep_WhenFlagOff_IsNoOp()
    {
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        var sut = CreateSut(attempts.Object, flagOn: false, new FakePlatformMercadoPagoClient(), new FakeTime(DateTime.UtcNow));
        Assert.Equal(0, await sut.SweepAsync());
        attempts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Sweep_SettlesCharge_AppendsDecidedConstancia_ClearsRefundPending()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var cancelId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(
            storeId, subId, Guid.NewGuid(), 15000m, "pay-sandbox-9", now, refundPending: true);

        var template = new LegalConstanciaTemplateRenderer();
        var pendingBody = template.Render(new ConstanciaTemplateModel
        {
            TramiteId = "ARREP-TEST-1",
            StoreId = storeId,
            StoreName = "Tienda",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = now.AddHours(-1),
            IssuedAtUtc = now.AddHours(-1),
            DecidedAtUtc = null,
            EffectiveAtUtc = null,
            KindIsBaja = false,
            KindIsArrepentimiento = true,
            IsRefundDecided = false,
            HasDeliveryChannel = false,
        });

        var prior = SubscriptionConstancia.Create(
            storeId, subId, cancelId,
            SubscriptionCancelReasons.Arrepentimiento,
            "ARREP-TEST-1",
            requestedAtUtc: now.AddHours(-1),
            contentBody: pendingBody,
            templateKey: ConstanciaTemplateKeys.Art10TerV1,
            createdAtUtc: now.AddHours(-1),
            version: 1,
            decidedAtUtc: now.AddHours(-1),
            effectiveAtUtc: now.AddHours(-1));

        var fakeMp = new FakePlatformMercadoPagoClient();
        fakeMp.NextRefundOutcome = PlatformRefundOutcome.Succeeded;

        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        attempts
            .Setup(a => a.ListRefundPendingChargesAsync(It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<SubscriptionCharge>)new List<SubscriptionCharge> { charge });
        attempts
            .Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt?)null);
        SubscriptionChargeRefundAttempt? added = null;
        attempts
            .Setup(a => a.AddAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => added = a)
            .Returns(Task.CompletedTask);
        attempts
            .Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constancias
            .Setup(c => c.FindLatestArrepentimientoForSubscriptionAsync(subId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        constancias
            .Setup(c => c.GetMaxVersionForCancellationRequestAsync(cancelId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        SubscriptionConstancia? appended = null;
        constancias
            .Setup(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstancia, CancellationToken>((c, _) => appended = c)
            .Returns(Task.CompletedTask);

        var view = new Mock<IConstanciaViewDelivery>(MockBehavior.Strict);
        view.Setup(v => v.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var stores = new Mock<IStoreRepository>(MockBehavior.Loose);
        stores.Setup(s => s.GetByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        var uow = new Mock<IUnitOfWork>(MockBehavior.Loose);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = new ArrepentimientoRefundTracker(
            Options.Create(new BillingOptions { ArrepentimientoAutoRefundEnabled = true }),
            attempts.Object,
            fakeMp,
            constancias.Object,
            template,
            view.Object,
            stores.Object,
            uow.Object,
            new FakeTenant(),
            new FakeTime(now),
            NullLogger<ArrepentimientoRefundTracker>.Instance);

        var touched = await sut.SweepAsync();
        Assert.Equal(1, touched);
        Assert.False(charge.RefundPending);
        Assert.NotNull(added);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, added!.Status);
        Assert.Equal(1, fakeMp.RefundPaymentCalls);
        Assert.Equal(added.IdempotencyKey, fakeMp.RefundIdempotencyKeys[0]);
        Assert.NotNull(appended);
        Assert.Equal(2, appended!.Version);
        Assert.Equal(prior.TramiteId, appended.TramiteId);
        Assert.Contains("quedó asentada el", appended.ContentBody, StringComparison.Ordinal);
        view.Verify(v => v.MarkAvailableAsync(appended, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sweep_SameIdempotencyKey_DoesNotDoubleRefund()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(
            storeId, subId, Guid.NewGuid(), 15000m, "pay-sandbox-9", now, refundPending: true);

        var existing = SubscriptionChargeRefundAttempt.CreatePending(
            storeId, charge.Id, charge.ProviderPaymentId, charge.AmountArs, now.AddMinutes(-5));
        existing.MarkRequested(now.AddMinutes(-4));
        existing.MarkSucceeded("ref-already", now.AddMinutes(-3));

        var fakeMp = new FakePlatformMercadoPagoClient();
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        attempts
            .Setup(a => a.ListRefundPendingChargesAsync(It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<SubscriptionCharge>)new List<SubscriptionCharge> { charge });
        attempts
            .Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        attempts
            .Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var template = new LegalConstanciaTemplateRenderer();
        var pendingBody = template.Render(new ConstanciaTemplateModel
        {
            TramiteId = "ARREP-TEST-2",
            StoreId = storeId,
            StoreName = "Tienda",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = now.AddHours(-1),
            IssuedAtUtc = now.AddHours(-1),
            KindIsArrepentimiento = true,
            IsRefundDecided = false,
        });
        var prior = SubscriptionConstancia.Create(
            storeId, subId, Guid.NewGuid(),
            SubscriptionCancelReasons.Arrepentimiento,
            "ARREP-TEST-2",
            requestedAtUtc: now.AddHours(-1),
            contentBody: pendingBody,
            templateKey: ConstanciaTemplateKeys.Art10TerV1,
            createdAtUtc: now.AddHours(-1),
            version: 1);

        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constancias
            .Setup(c => c.FindLatestArrepentimientoForSubscriptionAsync(subId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        constancias
            .Setup(c => c.GetMaxVersionForCancellationRequestAsync(prior.CancellationRequestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        constancias
            .Setup(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var view = new Mock<IConstanciaViewDelivery>(MockBehavior.Loose);
        view.Setup(v => v.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var uow = new Mock<IUnitOfWork>(MockBehavior.Loose);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = new ArrepentimientoRefundTracker(
            Options.Create(new BillingOptions { ArrepentimientoAutoRefundEnabled = true }),
            attempts.Object,
            fakeMp,
            constancias.Object,
            template,
            view.Object,
            Mock.Of<IStoreRepository>(),
            uow.Object,
            new FakeTenant(),
            new FakeTime(now),
            NullLogger<ArrepentimientoRefundTracker>.Instance);

        await sut.SweepAsync();
        Assert.Equal(0, fakeMp.RefundPaymentCalls);
        Assert.False(charge.RefundPending);
    }

    private static ArrepentimientoRefundTracker CreateSut(
        ISubscriptionChargeRefundAttemptRepository attempts,
        bool flagOn,
        FakePlatformMercadoPagoClient mp,
        TimeProvider time) =>
        new(
            Options.Create(new BillingOptions { ArrepentimientoAutoRefundEnabled = flagOn }),
            attempts,
            mp,
            Mock.Of<ISubscriptionConstanciaRepository>(),
            new LegalConstanciaTemplateRenderer(),
            Mock.Of<IConstanciaViewDelivery>(),
            Mock.Of<IStoreRepository>(),
            Mock.Of<IUnitOfWork>(),
            new FakeTenant(),
            time,
            NullLogger<ArrepentimientoRefundTracker>.Instance);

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
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}
