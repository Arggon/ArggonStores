using System.Reflection;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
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

    private static RequestSelfServiceCancelHandler CreateHandler(
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionCancellationRequestRepository cancelRequests,
        ISubscriptionBillingLedger ledger,
        IPlatformMercadoPagoClient platformMp,
        IStoreSubscriptionAccessCache accessCache,
        TimeProvider time,
        BillingOptions? options = null,
        ISubscriptionConstanciaRepository? constancias = null)
    {
        if (constancias is null)
        {
            var repo = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Loose);
            repo.Setup(r => r.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            constancias = repo.Object;
        }

        return new RequestSelfServiceCancelHandler(
            Options.Create(options ?? new BillingOptions { SubscriptionsEnabled = true, SelfServiceCancelEnabled = true }),
            subscriptions,
            cancelRequests,
            constancias,
            Mock.Of<IStoreRepository>(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult<Store?>(null)),
            new PlaceholderConstanciaTemplateRenderer(),
            new NoOpConstanciaDelivery(),
            new NoOpConstanciaViewDelivery(),
            ledger,
            platformMp,
            accessCache,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);
    }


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
        Assert.Equal(SelfServiceCancelErrorCodes.NoteTooLong, error!.Code);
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
        Assert.Equal(SelfServiceCancelErrorCodes.NoteTooLong, bad.Code);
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

        var handler = CreateHandler(
            subs.Object,
            cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            cache.Object,
            time);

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

        var handler = CreateHandler(
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.WindowClosed, conflict.Code);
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

        var handler = CreateHandler(
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.NotEligible, conflict.Code);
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

        var handler = CreateHandler(
            subs.Object,
            Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.NotEligible, conflict.Code);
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

        var handler = CreateHandler(
            subs.Object,
            cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpUnavailable, up.Code);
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

        var handler = CreateHandler(
            subs.Object,
            cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpPreapprovalMismatch, conflict.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_EmptyLocalExternalReference_DoesNotCancel()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));
        SetSubscriptionProp(sub, nameof(StoreSubscription.ExternalReference), "   ");

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", $"store:{StoreId}");

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpPreapprovalMismatch, conflict.Code);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
    }

    [Fact]
    public async Task Handle_EmptyRemoteExternalReference_DoesNotCancel()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference);
        fakeMp.SetPreapprovalExternalReference("preapproval-sandbox-1", " ");

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpPreapprovalMismatch, conflict.Code);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
    }

    [Fact]
    public async Task Handle_MpRejected_Returns502_NoStateChange()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference);
        fakeMp.CancelPreapprovalFault = new PlatformMercadoPagoRequestException("nope", statusCode: 400);

        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpRejected, up.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(1, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_PostCancelGetNull_FinalizesLocally()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        // No seed → GET null (404 recovery after prior MP cancel).

        SubscriptionCancellationRequest? saved = null;
        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        cancelRepo
            .Setup(r => r.FindLatestByStoreAndKindAsync(StoreId, SubscriptionCancelReasons.Baja, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => saved);
        cancelRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionCancellationRequest, CancellationToken>((r, _) => saved = r)
            .Returns(Task.CompletedTask);

        var constanciaRepo = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Loose);
        constanciaRepo.Setup(r => r.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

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
            constanciaRepo.Object,
            Mock.Of<IStoreRepository>(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult<Store?>(null)),
            new PlaceholderConstanciaTemplateRenderer(),
            new NoOpConstanciaDelivery(),
            new NoOpConstanciaViewDelivery(),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            cache.Object,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var ok = Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.False(string.IsNullOrWhiteSpace(ok.Response.TramiteId));
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
    }

    [Fact]
    public async Task Handle_MpGetInvalidNullSnapshot_KeepsPending_NoFinalize()
    {
        // #1264: Invalid (null/malformed snapshot) must not finalize — MP may still charge.
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.NextGetResult = PlatformPreapprovalGetResult.Invalid.Instance;

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpUnavailable, up.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_MpGetEmptyId_KeepsPending_NoFinalize()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference);
        fakeMp.SetPreapprovalId("preapproval-sandbox-1", "");

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpUnavailable, up.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_MpAlreadyCancelledAtMp_FinalizesWithoutCallingCancel()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference, status: "cancelled");

        SubscriptionCancellationRequest? saved = null;
        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        cancelRepo
            .Setup(r => r.FindLatestByStoreAndKindAsync(StoreId, SubscriptionCancelReasons.Baja, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => saved);
        cancelRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionCancellationRequest, CancellationToken>((r, _) => saved = r)
            .Returns(Task.CompletedTask);

        var constanciaRepo = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Loose);
        constanciaRepo.Setup(r => r.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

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
            constanciaRepo.Object,
            Mock.Of<IStoreRepository>(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult<Store?>(null)),
            new PlaceholderConstanciaTemplateRenderer(),
            new NoOpConstanciaDelivery(),
            new NoOpConstanciaViewDelivery(),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            cache.Object,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
    }

    [Fact]
    public async Task Handle_MpIdMismatch_DoesNotFinalize_AuditsWithoutSecrets()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference);
        fakeMp.SetPreapprovalId("preapproval-sandbox-1", "preapproval-other-id");

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpPreapprovalMismatch, conflict.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        Assert.DoesNotContain("preapproval-sandbox-1", conflict.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("preapproval-other-id", conflict.Detail, StringComparison.Ordinal);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_MpAlreadyCancelledIdMismatch_DoesNotFinalize()
    {
        // Id bind runs before the cancelled-status shortcut; a cancelled remote with the wrong id must not finalize.
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.SeedPreapproval("preapproval-sandbox-1", sub.ExternalReference, status: "cancelled");
        fakeMp.SetPreapprovalId("preapproval-sandbox-1", "preapproval-other-id");

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpPreapprovalMismatch, conflict.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(503, false)]
    [InlineData(429, true)]
    public async Task Handle_MpGetUpstreamFault_KeepsPending_NoFinalize(int statusCode, bool rateLimited)
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.NextGetFault = new PlatformMercadoPagoUpstreamException("upstream get", statusCode, rateLimited);

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpUnavailable, up.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        Assert.Equal(1, fakeMp.GetPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_MpGetRejected_KeepsPending_ReturnsMpRejected()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));
        sub.LinkMpPreapproval("preapproval-sandbox-1", now.AddDays(-9));

        var fakeMp = new ArggonStores.Tests.Billing.Sandbox.FakePlatformMercadoPagoClient();
        fakeMp.NextGetFault = new PlatformMercadoPagoRequestException("get rejected", 401);

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var up = Assert.IsType<RequestSelfServiceCancelResult.UpstreamUnavailable>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.MpRejected, up.Code);
        Assert.NotEqual(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(0, fakeMp.CancelPreapprovalCalls);
        cancelRepo.Verify(
            r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_DomainRace_ReturnsSpanishNotEligible_NotEnglishMessage()
    {
        var now = DateTime.Parse("2026-11-03T12:00:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));

        var calls = 0;
        var subs = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subs.Setup(s => s.GetTrackedByStoreIdForUpdateAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                calls++;
                if (calls >= 2)
                {
                    // Phase 3: already cancelled for a different reason → DomainValidationException.
                    SetSubscriptionProp(sub, nameof(StoreSubscription.Status), SubscriptionStatus.Cancelled);
                    SetSubscriptionProp(sub, nameof(StoreSubscription.CancelReason), SubscriptionCancelReasons.Arrepentimiento);
                    SetSubscriptionProp(sub, nameof(StoreSubscription.CancelledAt), now);
                }
                return sub;
            });

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        cancelRepo
            .Setup(r => r.FindLatestByStoreAndKindAsync(StoreId, SubscriptionCancelReasons.Arrepentimiento, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionCancellationRequest?)null);

        var handler = CreateHandler(
            subs.Object, cancelRepo.Object,
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
            time);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal(SelfServiceCancelErrorCodes.NotEligible, conflict.Code);
        Assert.Equal("La suscripción ya está cancelada.", conflict.Detail);
        Assert.DoesNotContain("Subscription is already", conflict.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Handle_DeliveryThrowsAfterCommit_StillReturnsSuccess()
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

        var constanciaRepo = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Loose);
        constanciaRepo.Setup(r => r.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var delivery = new Mock<IConstanciaDelivery>(MockBehavior.Strict);
        delivery.Setup(d => d.DeliverAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));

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
            constanciaRepo.Object,
            Mock.Of<IStoreRepository>(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult<Store?>(null)),
            new PlaceholderConstanciaTemplateRenderer(),
            delivery.Object,
            new NoOpConstanciaViewDelivery(),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            fakeMp,
            cache.Object,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        var ok = Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.False(string.IsNullOrWhiteSpace(ok.Response.TramiteId));
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        delivery.Verify(d => d.DeliverAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_Baja_ConstanciaUsesRealDecisionDate_IsRefundDecided()
    {
        var now = DateTime.Parse("2026-11-03T18:45:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-9), now.AddDays(-9), now.AddDays(-9).AddMonths(1));

        SubscriptionConstancia? savedConstancia = null;
        var constanciaRepo = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constanciaRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstancia, CancellationToken>((c, _) => savedConstancia = c)
            .Returns(Task.CompletedTask);

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        cancelRepo
            .Setup(r => r.FindLatestByStoreAndKindAsync(StoreId, SubscriptionCancelReasons.Baja, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionCancellationRequest?)null);
        cancelRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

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
            constanciaRepo.Object,
            Mock.Of<IStoreRepository>(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult<Store?>(null)),
            new LegalConstanciaTemplateRenderer(),
            new NoOpConstanciaDelivery(),
            new NoOpConstanciaViewDelivery(),
            Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            cache.Object,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
        });
        Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.NotNull(savedConstancia);
        Assert.Equal(now, savedConstancia!.DecidedAt);
        Assert.Equal(now, savedConstancia.EffectiveAt);
        Assert.DoesNotContain(
            "La decisión sobre el reintegro",
            savedConstancia.ContentBody,
            StringComparison.Ordinal);
        // Baja line uses DecidedAt; table uses EffectiveAt.
        Assert.Contains("03/11/2026 15:45", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.Contains("| Trámite efectivizado | 03/11/2026 15:45 (hora Argentina) |", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Pendiente de resolución", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.DoesNotContain("todavía está pendiente", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.Contains("Tu baja quedó registrada", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.DoesNotContain("quedó asentada el pendiente", savedConstancia.ContentBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Handle_Arrepentimiento_RefundPending_ConstanciaUsesPendingWording()
    {
        var now = DateTime.Parse("2026-11-03T18:45:00Z").ToUniversalTime();
        var time = new FakeTime(now);
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-5), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-3), now.AddDays(-3), now.AddDays(-3).AddMonths(1));

        var charge = SubscriptionCharge.CreateApproved(
            StoreId, sub.Id, SubscriptionPlan.SeedIds.B0, 19999m, "pay-arrep-1", now.AddDays(-3));
        var ledger = new Mock<ISubscriptionBillingLedger>(MockBehavior.Strict);
        ledger.Setup(l => l.ListApprovedChargesForSubscriptionAsync(sub.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { charge });

        SubscriptionConstancia? savedConstancia = null;
        var constanciaRepo = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constanciaRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstancia, CancellationToken>((c, _) => savedConstancia = c)
            .Returns(Task.CompletedTask);

        var cancelRepo = new Mock<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict);
        cancelRepo
            .Setup(r => r.FindLatestByStoreAndKindAsync(StoreId, SubscriptionCancelReasons.Arrepentimiento, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionCancellationRequest?)null);
        cancelRepo
            .Setup(r => r.AddAsync(It.IsAny<SubscriptionCancellationRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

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
            constanciaRepo.Object,
            Mock.Of<IStoreRepository>(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()) == Task.FromResult<Store?>(null)),
            new LegalConstanciaTemplateRenderer(),
            new NoOpConstanciaDelivery(),
            new NoOpConstanciaViewDelivery(),
            ledger.Object,
            Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
            cache.Object,
            new PassthroughUnitOfWork(),
            time,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);

        var result = await handler.HandleAsync(new RequestSelfServiceCancelCommand
        {
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
        });
        Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.True(charge.RefundPending);
        Assert.NotNull(savedConstancia);
        Assert.Contains(
            "vas a poder consultarla en Mi suscripción con el código **",
            savedConstancia!.ContentBody,
            StringComparison.Ordinal);
        Assert.Contains(savedConstancia.TramiteId, savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.Contains("| Trámite efectivizado | Pendiente de resolución |", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.DoesNotContain("quedó asentada el", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Pendiente de resolución (hora Argentina)", savedConstancia.ContentBody, StringComparison.Ordinal);
        Assert.False(ConstanciaArt10TerEmailGate.IsReady(savedConstancia, isRefundDecided: false, out var reason));
        Assert.Equal(ConstanciaArt10TerEmailGate.BlockReasonArrepentimientoDecisionPending, reason);
    }

    private static RequestSelfServiceCancelHandler CreateHandler(bool subscriptionsEnabled, bool selfService) =>
    CreateHandler(
        Mock.Of<IStoreSubscriptionRepository>(MockBehavior.Strict),
        Mock.Of<ISubscriptionCancellationRequestRepository>(MockBehavior.Strict),
        Mock.Of<ISubscriptionBillingLedger>(MockBehavior.Strict),
        Mock.Of<IPlatformMercadoPagoClient>(MockBehavior.Strict),
        Mock.Of<IStoreSubscriptionAccessCache>(MockBehavior.Strict),
        TimeProvider.System,
        options: new BillingOptions
        {
            SubscriptionsEnabled = subscriptionsEnabled,
            SelfServiceCancelEnabled = selfService,
        });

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

    private static void SetSubscriptionProp(StoreSubscription sub, string name, object? value)
    {
        var prop = typeof(StoreSubscription).GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(sub, value);
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}
