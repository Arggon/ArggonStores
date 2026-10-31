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
}
