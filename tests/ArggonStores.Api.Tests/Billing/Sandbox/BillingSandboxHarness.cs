using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Billing.Sandbox;







public sealed class BillingSandboxHarness
{
    public FakePlatformMercadoPagoClient PlatformMp { get; } = new();
    public FakeTimeProvider Clock { get; }
    public BillingOptions Options { get; }
    public string PlatformWebhookSecret { get; }
    public string? PreviousPlatformWebhookSecret { get; set; }

    public BillingSandboxHarness(
        DateTimeOffset? startUtc = null,
        BillingOptions? options = null,
        string platformWebhookSecret = "sandbox-platform-webhook-secret")
    {
        Clock = new FakeTimeProvider(startUtc ?? new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero));
        Options = options ?? BillingSandboxFixtures.ApprovedClocks();
        PlatformWebhookSecret = platformWebhookSecret;
    }

    public DateTime UtcNow => Clock.GetUtcNow().UtcDateTime;

    public void AdvanceDays(int days) => Clock.Advance(TimeSpan.FromDays(days));

    public StoreSubscription StartTrial(Guid? storeId = null) =>
        BillingSandboxFixtures.Trial(UtcNow, storeId);

    public async Task<(StoreSubscription Sub, PlatformPreapprovalSnapshot Preapproval)>
        StartActiveWithAuthorizedPreapprovalAsync(
            decimal amountArs = 19999m,
            Guid? storeId = null,
            CancellationToken ct = default)
    {
        var trialStart = UtcNow;
        var draft = BillingSandboxFixtures.Trial(trialStart, storeId);
        var created = await PlatformMp.CreatePreapprovalAsync(
            new PlatformPreapprovalCreateRequest(
                draft.ExternalReference, amountArs, "ARS",
                Reason: "sandbox",
                PayerEmail: null,
                BackUrl: null,
                IdempotencyKey: $"preapproval:{draft.ExternalReference}"), ct);
        var snap = PlatformMp.AuthorizePreapproval(created.PreapprovalId);
        var sub = BillingSandboxFixtures.ActiveWithPreapproval(trialStart, created.PreapprovalId, storeId);
        return (sub, snap);
    }


    public async Task<(StoreSubscription Sub, PlatformPaymentSnapshot Decline)>
        DeclineActiveRenewalAsync(StoreSubscription active, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(active.MpPreapprovalId))
            throw new InvalidOperationException("Active fixture needs MpPreapprovalId.");
        var decline = PlatformMp.SeedDeclinedPayment(active.MpPreapprovalId);
        _ = await PlatformMp.GetAuthorizedPaymentAsync(decline.Id, ct);
        active.EnterPastDue(UtcNow, UtcNow);
        return (active, decline);
    }

    public string BadSignatureHeader(string dataId = "pay-1") =>
        PlatformWebhookSignature.FormatHeader("1234567890", "deadbeef");

    public string ValidSignatureHeader(string dataId, DateTimeOffset? signedAt = null)
    {
        var (ts, v1) = PlatformWebhookSignature.Sign(
            dataId, PlatformWebhookSecret, signedAt ?? Clock.GetUtcNow());
        return PlatformWebhookSignature.FormatHeader(ts, v1);
    }

    public bool VerifySignature(string header, string dataId) =>
        PlatformWebhookSignature.TryVerify(
            header,
            dataId,
            PreviousPlatformWebhookSecret is null
                ? [PlatformWebhookSecret]
                : [PlatformWebhookSecret, PreviousPlatformWebhookSecret],
            maxAge: TimeSpan.FromHours(24),
            now: Clock.GetUtcNow());

    public PlatformPaymentSnapshot SeedMissedApprovedPayment(string preapprovalId, decimal? amount = null) =>
        PlatformMp.SeedApprovedPayment(preapprovalId, amount);

    public IReadOnlyList<PlatformPaymentSnapshot> UnfetchedForReconcile(string preapprovalId) =>
        PlatformMp.ListUnfetchedPayments(preapprovalId);

    public IReadOnlyList<StoreSubscriptionEvent> TickGapClocks(StoreSubscription sub) =>
        BillingSandboxFixtures.DriveGapClocks(sub, UtcNow, Options);




    public StoreSubscriptionEvent? NoticeBandUpgrade(
        StoreSubscription sub,
        Guid higherPlanId,
        int? noticeDays = null)
    {
        var days = noticeDays ?? Math.Max(15, Options.BandUpgradeNoticeDays);
        return sub.NoticeHigherBand(higherPlanId, UtcNow, UtcNow.AddDays(days));
    }




    public async Task<(StoreSubscriptionEvent Applied, PlatformPreapprovalSnapshot Updated)>
        ApplyDueBandUpgradeAsync(
            StoreSubscription sub,
            Guid pendingPlanId,
            decimal serverAmountArs,
            CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(sub.MpPreapprovalId))
            throw new InvalidOperationException("Active fixture needs MpPreapprovalId.");
        var applied = sub.ApplyPendingBandPlan(pendingPlanId, UtcNow);
        var key = BandGmvMath.AmountPutIdempotencyKey(
            sub.StoreId, sub.MpPreapprovalId, serverAmountArs, pendingPlanId);
        var updated = await PlatformMp.UpdatePreapprovalAmountAsync(
            sub.MpPreapprovalId, serverAmountArs, key, ct);
        return (applied, updated);
    }


    public bool ObserveDowngradeCycle(StoreSubscription sub, Guid lowerPlanId)
        => sub.ObserveDowngradeCycle(lowerPlanId, Options.BandDowngradeCycles, UtcNow);





    public async Task<bool> ReconcilePreapprovalAmountIfNeededAsync(
        StoreSubscription sub,
        decimal committedPlanAmountArs,
        int maxAttempts = 2,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(sub.MpPreapprovalId))
            return false;
        var snap = (await PlatformMp.GetPreapprovalAsync(sub.MpPreapprovalId, ct)).SnapshotOrNull();
        if (snap is null)
            return false;
        if (BandGmvMath.AmountsMatch(snap.AutoRecurringAmount, committedPlanAmountArs))
            return false;

        Exception? last = null;
        for (var attempt = 1; attempt <= Math.Clamp(maxAttempts, 1, 5); attempt++)
        {
            try
            {
                var key = BandGmvMath.AmountPutIdempotencyKey(
                    sub.StoreId, sub.MpPreapprovalId!, committedPlanAmountArs, sub.PlanId);
                await PlatformMp.UpdatePreapprovalAmountAsync(
                    sub.MpPreapprovalId!, committedPlanAmountArs, key, ct);
                return true;
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }
        if (last is not null)
            throw last;
        return false;
    }
}
