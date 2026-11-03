using System.Reflection;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing;

public class RequestSelfServiceCancelHandlerTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("hola", "hola")]
    [InlineData("  hola  ", "hola")]
    public void TrySanitizeNote_TrimsAndAllowsShort(string? raw, string? expected)
    {
        Assert.True(RequestSelfServiceCancelHandler.TrySanitizeNote(raw, out var note, out var error));
        Assert.Null(error);
        Assert.Equal(expected, note);
    }

    [Fact]
    public void TrySanitizeNote_RejectsOver500()
    {
        var raw = new string('x', 501);
        Assert.False(RequestSelfServiceCancelHandler.TrySanitizeNote(raw, out _, out var error));
        Assert.Equal("note_too_long", error!.Code);
    }

    [Fact]
    public void TrySanitizeNote_StripsControlChars()
    {
        Assert.True(RequestSelfServiceCancelHandler.TrySanitizeNote("a\0b\nc", out var note, out _));
        Assert.Equal("abc", note);
    }

    [Fact]
    public async Task Handle_FlagOff_ReturnsNotFound()
    {
        var handler = CreateHandler(subscriptionsEnabled: true, selfService: false);
        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        Assert.IsType<RequestSelfServiceCancelResult.NotFound>(result);
    }

    [Fact]
    public async Task Handle_NoteTooLong_ReturnsBadRequest()
    {
        var handler = CreateHandler(subscriptionsEnabled: true, selfService: true);
        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
            Note = new string('x', 501),
        });
        var bad = Assert.IsType<RequestSelfServiceCancelResult.BadRequest>(result);
        Assert.Equal("note_too_long", bad.Code);
    }

    [Fact]
    public async Task Handle_Baja_Success_CancelsMp_WritesTramite_IdempotentReplay()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference);

        SubscriptionCancellationRequest? saved = null;
        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        cancelRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionCancellationRequest, CancellationToken>((r, _) => saved = r)
            .Returns(Task.CompletedTask);
        cancelRepo
            .Setup(r => r.FindLatestByStoreAndKindAsync(StoreId, SubscriptionCancelReasons.Baja, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => saved);

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
        subs.Setup(s => s.AddEventAsync(It.IsAny<StoreSubscriptionEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cache = new Mock<IStoreSubscriptionAccessCache>(MockBehavior.Strict);
        cache.Setup(c => c.Invalidate(StoreId));

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            cache.Object,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var first = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
            Note = "  opcional  ",
        });

        var ok = Assert.IsType<RequestSelfServiceCancelResult.Ok>(first);
        Assert.True(ok.Response.Ok);
        Assert.False(string.IsNullOrWhiteSpace(ok.Response.TramiteId));
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(SubscriptionCancelReasons.Baja, sub.CancelReason);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
        Assert.Equal(1, fakeMp.CancelPreapprovalCalls);
        Assert.NotNull(saved);
        Assert.Equal("opcional", saved!.Note);

        var second = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var ok2 = Assert.IsType<RequestSelfServiceCancelResult.Ok>(second);
        Assert.Equal(ok.Response.TramiteId, ok2.Response.TramiteId);
        Assert.Equal(1, fakeMp.CancelPreapprovalCalls);
    }

    [Fact]
    public async Task Handle_Arrepentimiento_WindowClosed_Returns409Code()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-40), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(-30).AddMonths(1));

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal("window_closed", conflict.Code);
    }

    [Fact]
    public async Task Handle_Arrepentimiento_TrialNoPeriod_ReturnsNotEligible()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-2), SubscriptionPlan.SeedIds.B0);

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal("not_eligible", conflict.Code);
    }

    [Theory]
    [InlineData(SubscriptionCancelReasons.MpAutoCancel)]
    [InlineData(SubscriptionCancelReasons.Admin)]
    [InlineData(SubscriptionCancelReasons.RetentionElapsed)]
    public async Task Handle_AlreadyCancelledOtherReason_ReturnsNotEligible(string otherReason)
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        if (otherReason == SubscriptionCancelReasons.MpAutoCancel)
            sub.CancelFromMercadoPago(now.AddDays(-1));
        else
            ForceCancel(sub, otherReason, now.AddDays(-1));

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal("not_eligible", conflict.Code);
        Assert.Equal(otherReason, sub.CancelReason);
    }

    [Fact]
    public async Task Handle_MpUpstream502_NoStateChange_ReturnsMpUnavailable()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference);
        fakeMp.CancelPreapprovalFault = new PlatformMercadoPagoUpstreamException("upstream", 502);

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal("mp_unavailable", up.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
        Assert.Equal(1, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_MpPreapprovalExternalReferenceMismatch_DoesNotCancel_AuditsSafeError()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", "store:00000000-0000-0000-0000-000000000099");

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal("mp_preapproval_mismatch", conflict.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static RequestSelfServiceCancelHandler CreateHandler(bool subscriptionsEnabled, bool selfService) =>
        new(
            Options.Create(new BillingOptions
            {
                SubscriptionsEnabled = subscriptionsEnabled,
                SelfServiceCancelEnabled = selfService,
            }),
            Mock.Of<IStoreSubscriptionRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            new PassthroughUnitOfWork(),
            TimeProvider.System,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

    private static void ForceCancel(StoreSubscription sub, string reason, DateTime at)
    {
        SetPrivate(sub, nameof(StoreSubscription.Status), SubscriptionStatus.Cancelled);
        SetPrivate(sub, nameof(StoreSubscription.CancelReason), reason);
        SetPrivate(sub, nameof(StoreSubscription.CancelledAt), at);
    }

    private static void SetPrivate(object target, string propertyName, object? value)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(propertyName);
        prop.SetValue(target, value);
    }

    private sealed class PassthroughUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(1);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default) =>
            operation(cancellationToken);

        public void ClearChangeTracker()
        {
        }
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}
