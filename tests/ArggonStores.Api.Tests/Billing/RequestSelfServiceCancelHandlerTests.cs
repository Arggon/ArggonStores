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
        var handler = CreateHandler(subscriptionsEnabled: true, selfService: false, out _);
        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        Assert.IsType<RequestSelfServiceCancelResult.NotFound>(result);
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

        var uow = new Mock<IUnitOfWork>(MockBehavior.Strict);
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<RequestSelfServiceCancelResult>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<RequestSelfServiceCancelResult>>, CancellationToken>((op, ct) => op(ct));
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var cache = new Mock<IStoreSubscriptionAccessCache>(MockBehavior.Strict);
        cache.Setup(c => c.Invalidate(StoreId));

        var ledger = new Mock<ISubscriptionBillingLedger>(MockBehavior.Strict);

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            cancelRepo.Object,
            ledger.Object,
            fakeMp,
            cache.Object,
            uow.Object,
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
        Assert.Equal(1, fakeMp.CancelPreapprovalCalls);
        Assert.NotNull(saved);
        Assert.Equal("opcional", saved!.Note);

        // Idempotent second call — no second MP cancel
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

        var uow = new Mock<IUnitOfWork>(MockBehavior.Strict);
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<RequestSelfServiceCancelResult>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<RequestSelfServiceCancelResult>>, CancellationToken>((op, ct) => op(ct));

        var handler = new RequestSelfServiceCancelHandler(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            uow.Object,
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

    private static RequestSelfServiceCancelHandler CreateHandler(
        bool subscriptionsEnabled,
        bool selfService,
        out Mock<IUnitOfWork> uow)
    {
        uow = new Mock<IUnitOfWork>(MockBehavior.Strict);
        return new RequestSelfServiceCancelHandler(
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
            uow.Object,
            TimeProvider.System,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}
