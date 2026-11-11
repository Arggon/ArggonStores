using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// Harness self-tests for #976b. No live MP, no Slice 3 HTTP endpoint.
/// Proves QA can drive trial / decline / signature / duplicate / missed-reconcile
/// fixtures without an Engineer sitting in.
/// </summary>
public class BillingSandboxHarnessTests
{
    [Fact]
    public void Trial_ThenGapClocks_ReachReadOnly_ThenSuspended_TrialPath_7_14()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var sub = h.StartTrial();
        Assert.Equal(SubscriptionStatus.Trial, sub.Status);

        // Jump to trial end and enter awaiting (Slice 4 gap job would do this).
        h.Clock.Advance(sub.TrialEndsAt - h.UtcNow);
        sub.EnterAwaitingPaymentMethodEndOfTrial(h.UtcNow);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.EndOfTrialGrace, sub.AccessMode);

        h.AdvanceDays(7);
        h.TickGapClocks(sub);
        Assert.Equal(SubscriptionStatus.ReadOnly, sub.Status);

        h.AdvanceDays(7); // day 14 from GraceStartedAt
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

        h.AdvanceDays(15); // day 30 from GraceStartedAt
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

        // Rotation: previous secret still accepted during overlap.
        var oldSecret = h.PlatformWebhookSecret;
        h.PreviousPlatformWebhookSecret = oldSecret;
        // Simulate rotated secret by verifying with Previous set; Sign still uses current.
        // Sign under the previous secret and ensure Verify accepts it while Previous is set.
        var (ts, v1) = PlatformWebhookSignature.Sign(dataId, oldSecret, h.Clock.GetUtcNow());
        var headerOld = PlatformWebhookSignature.FormatHeader(ts, v1);
        Assert.True(h.VerifySignature(headerOld, dataId));

        // After overlap ends (Previous cleared), old secret is rejected.
        h.PreviousPlatformWebhookSecret = null;
        // Re-key: treat PlatformWebhookSecret as the new one by verifying old header fails
        // when only a different secret is configured.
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
        // Still a single seeded payment — apply-layer idempotency is Slice 3 / charge unique.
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

        // Reconcile-style fetch then list is empty (same as webhook would have done).
        _ = await h.PlatformMp.GetAuthorizedPaymentAsync(missed.Id);
        Assert.Empty(h.UnfetchedForReconcile(pre.Id));
    }

    [Fact]
    public void ShopperOrderReconcile_Row_PointsAtExisting748bStubs()
    {
        // Matrix row "Reconciliation of a missed notification (#748)" for shopper orders
        // is covered by MercadoPagoOrderReconcilerUnitTests (IMercadoPagoPaymentReader stubs).
        // This assertion keeps the harness docs honest: subscription reconcile uses
        // FakePlatformMercadoPagoClient; shopper-order reconcile uses the #748b fakes.
        var shopperReconcilerTests = typeof(BillingSandboxHarnessTests).Assembly
            .GetTypes()
            .Any(t => t.Name == "MercadoPagoOrderReconcilerUnitTests");
        Assert.True(shopperReconcilerTests);
    }

    /// <summary>
    /// 976c row R4 — plan upgrade (and downgrade) against fake platform MP only.
    /// Amount comes from server plan AmountArs; never client GMV (T19).
    /// </summary>
    [Fact]
    public async Task R4_PlanUpgrade_ThenDowngrade_PutsServerAmountOnFakeMp()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        // B0 fee 19.999; B1 fee 44.999 (SubscriptionPlan seed catalog).
        const decimal b0Amount = 19999m;
        const decimal b1Amount = 44999m;
        var (sub, pre) = await h.StartActiveWithAuthorizedPreapprovalAsync(amountArs: b0Amount);
        // Bind current period so downgrade cycle counting works.
        sub.RefreshCurrentPeriod(h.UtcNow, h.UtcNow, h.UtcNow.AddMonths(1));

        Assert.Equal(SubscriptionPlan.SeedIds.B0, sub.PlanId);

        // Upgrade notice → wait ≥15d → apply + PUT B1 amount.
        var notice = h.NoticeBandUpgrade(sub, SubscriptionPlan.SeedIds.B1);
        Assert.NotNull(notice);
        Assert.Equal(SubscriptionPlan.SeedIds.B1, sub.PendingPlanId);

        h.AdvanceDays(15);
        var (applied, updated) = await h.ApplyDueBandUpgradeAsync(
            sub, SubscriptionPlan.SeedIds.B1, b1Amount);
        Assert.Equal(StoreSubscriptionEvent.Reasons.BandApplied, applied.Reason);
        Assert.Equal(SubscriptionPlan.SeedIds.B1, sub.PlanId);
        Assert.Null(sub.PendingPlanId);
        Assert.Equal(b1Amount, updated.AutoRecurringAmount);
        Assert.Contains(
            h.PlatformMp.AmountUpdates,
            u => u.PreapprovalId == pre.Id && u.AmountArs == b1Amount);

        // Downgrade hysteresis: 2 consecutive cycles at/below lower band → pending → PUT B0.
        sub.RefreshCurrentPeriod(h.UtcNow, h.UtcNow, h.UtcNow.AddMonths(1));
        Assert.False(h.ObserveDowngradeCycle(sub, SubscriptionPlan.SeedIds.B0)); // streak 1
        Assert.Null(sub.PendingPlanId);

        h.AdvanceDays(30);
        sub.RefreshCurrentPeriod(h.UtcNow, h.UtcNow, h.UtcNow.AddMonths(1));
        Assert.True(h.ObserveDowngradeCycle(sub, SubscriptionPlan.SeedIds.B0)); // streak 2 → pending
        Assert.Equal(SubscriptionPlan.SeedIds.B0, sub.PendingPlanId);

        var (appliedDown, updatedDown) = await h.ApplyDueBandUpgradeAsync(
            sub, SubscriptionPlan.SeedIds.B0, b0Amount);
        Assert.Equal(SubscriptionPlan.SeedIds.B0, sub.PlanId);
        Assert.Equal(b0Amount, updatedDown.AutoRecurringAmount);
        Assert.Equal(2, h.PlatformMp.UpdatePreapprovalAmountCalls);
        Assert.Equal(StoreSubscriptionEvent.Reasons.BandApplied, appliedDown.Reason);
    }

    /// <summary>
    /// PD5: after MP auto-cancel, re-subscribe clears the stale preapproval id and enters
    /// AwaitingPaymentMethod + BillingOnly (no PastDue grace) before a new create.
    /// </summary>
    [Fact]
    public async Task Pd5_MpAutoCancel_Resubscribe_ClearsPreapproval_EntersBillingOnly()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));
        var (active, pre) = await h.StartActiveWithAuthorizedPreapprovalAsync();
        h.PlatformMp.CancelPreapproval(pre.Id);
        var cancelledEvt = active.CancelFromMercadoPago(h.UtcNow);
        Assert.NotNull(cancelledEvt);
        Assert.Equal(SubscriptionStatus.Cancelled, active.Status);
        Assert.Equal(SubscriptionCancelReasons.MpAutoCancel, active.CancelReason);
        Assert.False(string.IsNullOrEmpty(active.MpPreapprovalId));

        var cleared = active.ClearMpPreapprovalForResubscribe(h.UtcNow);
        Assert.NotNull(cleared);
        Assert.Null(active.MpPreapprovalId);
        active.EnterAwaitingPaymentMethodBillingOnly(h.UtcNow);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, active.Status);
        Assert.Equal(SubscriptionAccessMode.BillingOnly, active.AccessMode);

        var created = await h.PlatformMp.CreatePreapprovalAsync(
            new PlatformPreapprovalCreateRequest(
                active.ExternalReference,
                19999m,
                "ARS",
                Reason: "resubscribe",
                PayerEmail: null,
                BackUrl: null,
                IdempotencyKey: $"preapproval:{active.ExternalReference}:2"));
        active.LinkMpPreapproval(created.PreapprovalId, h.UtcNow);
        Assert.Equal(created.PreapprovalId, active.MpPreapprovalId);
        Assert.NotEqual(pre.Id, active.MpPreapprovalId);
    }

    /// <summary>
    /// Amount reconcile: simulated MP PUT failure after plan flip; next sweep retries and converges.
    /// No schema — committed amount is SubscriptionPlan.AmountArs.
    /// </summary>
    [Fact]
    public async Task R4_AmountReconcile_AfterFailedPut_NextSweepConverges()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
        const decimal b0Amount = 19999m;
        const decimal b1Amount = 44999m;
        var (sub, pre) = await h.StartActiveWithAuthorizedPreapprovalAsync(amountArs: b0Amount);
        Assert.Equal(b0Amount, (await h.PlatformMp.GetPreapprovalAsync(pre.Id)).SnapshotOrNull()!.AutoRecurringAmount);

        h.NoticeBandUpgrade(sub, SubscriptionPlan.SeedIds.B1);
        h.AdvanceDays(15);

        h.PlatformMp.FailNextAmountUpdates = 1;
        await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(async () =>
            await h.ApplyDueBandUpgradeAsync(sub, SubscriptionPlan.SeedIds.B1, b1Amount));
        Assert.Equal(SubscriptionPlan.SeedIds.B1, sub.PlanId);
        // MP still on B0 after failed PUT.
        Assert.Equal(b0Amount, (await h.PlatformMp.GetPreapprovalAsync(pre.Id)).SnapshotOrNull()!.AutoRecurringAmount);
        Assert.Equal(1, h.PlatformMp.UpdatePreapprovalAmountCalls);

        // Next sweep reconcile → PUT B1.
        var put = await h.ReconcilePreapprovalAmountIfNeededAsync(sub, b1Amount);
        Assert.True(put);
        Assert.Equal(b1Amount, (await h.PlatformMp.GetPreapprovalAsync(pre.Id)).SnapshotOrNull()!.AutoRecurringAmount);
        Assert.Equal(2, h.PlatformMp.UpdatePreapprovalAmountCalls);
    }

    [Fact]
    public async Task R4_AmountReconcile_NoPut_WhenAmountsAlreadyMatch()
    {
        var h = new BillingSandboxHarness(new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero));
        const decimal b0Amount = 19999m;
        var (sub, pre) = await h.StartActiveWithAuthorizedPreapprovalAsync(amountArs: b0Amount);
        var before = h.PlatformMp.UpdatePreapprovalAmountCalls;
        var put = await h.ReconcilePreapprovalAmountIfNeededAsync(sub, b0Amount);
        Assert.False(put);
        Assert.Equal(before, h.PlatformMp.UpdatePreapprovalAmountCalls);
        Assert.Equal(b0Amount, (await h.PlatformMp.GetPreapprovalAsync(pre.Id)).SnapshotOrNull()!.AutoRecurringAmount);
    }

    [Fact]
    public void Gmv_NetPos_VoidsNeverAdd()
    {
        // Finance §2.1: voids excluded so a store is never overcharged.
        var completed = BandGmvMath.NetPosSaleContribution(SaleStatus.Completed, 50_000m);
        var voided = BandGmvMath.NetPosSaleContribution(SaleStatus.Voided, 50_000m);
        Assert.Equal(50_000m, completed);
        Assert.Equal(0m, voided);
        Assert.Equal(
            50_000m,
            completed + voided); // net of one completed + one voided twin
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
        Assert.Equal("cancelled", (await h.PlatformMp.GetPreapprovalAsync(pre.Id)).SnapshotOrNull()!.Status);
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
        var snap = (await h.PlatformMp.GetPreapprovalAsync(pre.Id)).SnapshotOrNull();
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

}
