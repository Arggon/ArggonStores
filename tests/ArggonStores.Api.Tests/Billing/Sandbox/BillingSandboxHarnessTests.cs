using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// Harness self-tests for #976b / #745 R3. No live MP, no Slice 3 HTTP endpoint.
/// Proves QA can drive trial / decline / signature / duplicate / missed-reconcile /
/// baja / arrepentimiento fixtures without an Engineer sitting in.
/// </summary>
public class BillingSandboxHarnessTests
{
    [Fact]
    public void Trial_ThenGapClocks_ReachReadOnly_ThenSuspended_TrialPath_7_14()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var sub = h.StartTrial();
        Assert.Equal(SubscriptionStatus.Trial, sub.Status);

        h.Clock.Advance(sub.TrialEndsAt - h.UtcNow);
        sub.EnterAwaitingPaymentMethodEndOfTrial(h.UtcNow);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.EndOfTrialGrace, sub.AccessMode);

        h.AdvanceDays(7);
        h.TickGapClocks(sub);
        Assert.Equal(SubscriptionStatus.ReadOnly, sub.Status);

        h.AdvanceDays(7);
        h.TickGapClocks(sub);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
    }

    [Fact]
    public async Task Decline_ThenGapClocks_ReachReadOnly_ThenSuspended_PastDue_15_30()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var (active, _) = await h.StartActiveWithAuthorizedPreapprovalAsync();
        Assert.Equal(SubscriptionStatus.Active, active.Status);
        Assert.False(string.IsNullOrEmpty(active.MpPreapprovalId));

        var (pastDue, decline) = await h.DeclineActiveRenewalAsync(active);
        Assert.Equal(SubscriptionStatus.PastDue, pastDue.Status);
        Assert.Equal(SubscriptionGraceKind.PastDue, pastDue.GraceKind);
        Assert.Equal("rejected", decline.Status);

        h.AdvanceDays(15);
        h.TickGapClocks(pastDue);
        Assert.Equal(SubscriptionStatus.ReadOnly, pastDue.Status);

        h.AdvanceDays(15);
        h.TickGapClocks(pastDue);
        Assert.Equal(SubscriptionStatus.Suspended, pastDue.Status);
    }

    [Fact]
    public void Signature_ValidAccept_BadReject_RotationOverlap()
    {
        var h = new BillingSandboxHarness();
        const string dataId = "pay-rotation-1";

        var good = h.ValidSignatureHeader(dataId);
        Assert.True(h.VerifySignature(good, dataId));
        Assert.False(h.VerifySignature(h.BadSignatureHeader(dataId), dataId));

        var oldSecret = h.PlatformWebhookSecret;
        h.PreviousPlatformWebhookSecret = oldSecret;
        var (ts, v1) = PlatformWebhookSignature.Sign(dataId, oldSecret, h.Clock.GetUtcNow());
        var headerOld = PlatformWebhookSignature.FormatHeader(ts, v1);
        Assert.True(h.VerifySignature(headerOld, dataId));

        h.PreviousPlatformWebhookSecret = null;
        var h2 = new BillingSandboxHarness(platformWebhookSecret: "brand-new-secret");
        Assert.False(h2.VerifySignature(headerOld, dataId));
    }

    [Fact]
    public async Task DuplicateWebhookFetch_SamePayment_DoesNotDuplicateSeed()
    {
        var h = new BillingSandboxHarness();
        var (_, pre) = await h.StartActiveWithAuthorizedPreapprovalAsync();
        var pay = h.PlatformMp.SeedApprovedPayment(pre.Id, paymentId: "pay-dup-1");

        var first = await h.PlatformMp.GetAuthorizedPaymentAsync(pay.Id);
        var second = await h.PlatformMp.GetAuthorizedPaymentAsync(pay.Id);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first!.Id, second!.Id);
        Assert.Equal(2, h.PlatformMp.GetAuthorizedPaymentCalls);
        Assert.Equal(pay.Id, first.Id);
    }

    [Fact]
    public async Task MissedNotification_ReconcileListsUnfetchedApprovedOnce()
    {
        var h = new BillingSandboxHarness();
        var (_, pre) = await h.StartActiveWithAuthorizedPreapprovalAsync();
        var missed = h.SeedMissedApprovedPayment(pre.Id, amount: 19999m);

        var pending = h.UnfetchedForReconcile(pre.Id);
        Assert.Contains(pending, p => p.Id == missed.Id);

        _ = await h.PlatformMp.GetAuthorizedPaymentAsync(missed.Id);
        Assert.Empty(h.UnfetchedForReconcile(pre.Id));
    }

    [Fact]
    public void ShopperOrderReconcile_Row_PointsAtExisting748bStubs()
    {
        var shopperReconcilerTests = typeof(BillingSandboxHarnessTests).Assembly
            .GetTypes()
            .Any(t => t.Name == "MercadoPagoOrderReconcilerUnitTests");
        Assert.True(shopperReconcilerTests);
    }

    // ── #745 / 976c R3 — baja + arrepentimiento on fake MP (#1090 harness style) ──

    [Fact]
    public async Task R3_Baja_CancelsPreapproval_WritesRequestLogAndTramiteId()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var (sub, pre, cancel) = await h.StartR3CancelSessionAsync();

        var result = await cancel.BajaAsync(sub.StoreId, note: "  opcional  ");
        var ok = Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.True(ok.Response.Ok);
        Assert.False(string.IsNullOrWhiteSpace(ok.Response.TramiteId));

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(SubscriptionCancelReasons.Baja, sub.CancelReason);
        Assert.Equal(1, h.PlatformMp.CancelPreapprovalCalls);
        var snap = await h.PlatformMp.GetPreapprovalAsync(pre.Id);
        Assert.Equal("cancelled", snap!.Status);

        Assert.Single(cancel.RequestLog);
        Assert.Equal(ok.Response.TramiteId, cancel.RequestLog[0].TramiteId);
        Assert.Equal(SubscriptionCancelReasons.Baja, cancel.RequestLog[0].Kind);
        Assert.Equal("opcional", cancel.RequestLog[0].Note);
        Assert.Equal(pre.Id, cancel.RequestLog[0].MpPreapprovalId);
        Assert.Single(cancel.Constancias);
        Assert.Equal(ok.Response.TramiteId, cancel.Constancias[0].TramiteId);
        Assert.Equal(SubscriptionConstancia.ChannelPending, cancel.Constancias[0].Channel);
        Assert.Equal(cancel.RequestLog[0].RequestedAt.AddHours(72), cancel.Constancias[0].DueByAt);
        Assert.Contains(cancel.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MerchantBaja);
        Assert.Contains(cancel.InvalidatedStoreIds, id => id == sub.StoreId);
    }

    [Fact]
    public async Task R3_Baja_Idempotent_SameTramiteId_NoSecondMpCancel()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var (sub, _, cancel) = await h.StartR3CancelSessionAsync();

        var first = Assert.IsType<RequestSelfServiceCancelResult.Ok>(await cancel.BajaAsync(sub.StoreId));
        var second = Assert.IsType<RequestSelfServiceCancelResult.Ok>(await cancel.BajaAsync(sub.StoreId));

        Assert.Equal(first.Response.TramiteId, second.Response.TramiteId);
        Assert.Equal(1, h.PlatformMp.CancelPreapprovalCalls);
        Assert.Single(cancel.RequestLog);
        Assert.Single(cancel.Constancias);
    }

    [Fact]
    public async Task R3_Arrepentimiento_WithinWindow_SetsRefundPending_CancelsPreapproval()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var (sub, pre, cancel) = await h.StartR3CancelSessionAsync();
        cancel.SeedApprovedCharge(sub, providerPaymentId: "pay-r3-arr-1");

        h.AdvanceDays(3);
        var result = await cancel.ArrepentimientoAsync(sub.StoreId);
        var ok = Assert.IsType<RequestSelfServiceCancelResult.Ok>(result);
        Assert.False(string.IsNullOrWhiteSpace(ok.Response.TramiteId));

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(SubscriptionCancelReasons.Arrepentimiento, sub.CancelReason);
        Assert.Equal(1, h.PlatformMp.CancelPreapprovalCalls);
        Assert.Equal("cancelled", (await h.PlatformMp.GetPreapprovalAsync(pre.Id))!.Status);
        Assert.Single(cancel.RequestLog);
        Assert.Equal(ok.Response.TramiteId, cancel.RequestLog[0].TramiteId);
        Assert.Equal(SubscriptionCancelReasons.Arrepentimiento, cancel.RequestLog[0].Kind);
        Assert.Single(cancel.Constancias);
        Assert.Equal(ok.Response.TramiteId, cancel.Constancias[0].TramiteId);
        Assert.Equal(SubscriptionCancelReasons.Arrepentimiento, cancel.Constancias[0].Kind);
        Assert.All(cancel.Charges, c => Assert.True(c.RefundPending));
        Assert.Contains(cancel.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MerchantArrepentimiento);
    }

    [Fact]
    public async Task R3_Arrepentimiento_After10Days_WindowClosed()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var (sub, _, cancel) = await h.StartR3CancelSessionAsync();

        h.AdvanceDays(11);
        var result = await cancel.ArrepentimientoAsync(sub.StoreId);
        var conflict = Assert.IsType<RequestSelfServiceCancelResult.Conflict>(result);
        Assert.Equal("window_closed", conflict.Code);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(0, h.PlatformMp.CancelPreapprovalCalls);
        Assert.Empty(cancel.RequestLog);
    }

    [Fact]
    public async Task R3_Arrepentimiento_Idempotent_SameTramiteId()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var (sub, _, cancel) = await h.StartR3CancelSessionAsync();
        cancel.SeedApprovedCharge(sub, "pay-r3-arr-idem");

        var first = Assert.IsType<RequestSelfServiceCancelResult.Ok>(
            await cancel.ArrepentimientoAsync(sub.StoreId));
        var second = Assert.IsType<RequestSelfServiceCancelResult.Ok>(
            await cancel.ArrepentimientoAsync(sub.StoreId));

        Assert.Equal(first.Response.TramiteId, second.Response.TramiteId);
        Assert.Equal(1, h.PlatformMp.CancelPreapprovalCalls);
        Assert.Single(cancel.RequestLog);
    }
}
