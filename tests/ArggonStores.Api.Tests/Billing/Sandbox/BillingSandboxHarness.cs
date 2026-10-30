using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// QA-facing entry points for the #976b sandbox matrix (stubs only).
/// See <c>ArggonManager/docs/runbooks/billing-sandbox-matrix.md</c>.
/// Does not call live Mercado Pago. Subscription webhook HTTP apply needs
/// #973 Slice 3; until then, drive domain + fake MP + signature helpers here.
/// </summary>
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

    public async Task<(StoreSubscription Sub, SandboxPreapprovalSnapshot Preapproval)>
        StartActiveWithAuthorizedPreapprovalAsync(
            decimal amountArs = 19999m,
            Guid? storeId = null,
            CancellationToken ct = default)
    {
        var trialStart = UtcNow;
        var draft = BillingSandboxFixtures.Trial(trialStart, storeId);
        var created = await PlatformMp.CreatePreapprovalAsync(
            new SandboxPreapprovalCreateRequest(
                draft.ExternalReference, amountArs, "ARS", PayerEmail: null), ct);
        PlatformMp.AuthorizePreapproval(created.Id);
        var sub = BillingSandboxFixtures.ActiveWithPreapproval(trialStart, created.Id, storeId);
        return (sub, created);
    }

    /// <summary>Matrix: declined renewal → PastDue (domain). Seed declined payment on the fake.</summary>
    public async Task<(StoreSubscription Sub, SandboxAuthorizedPaymentSnapshot Decline)>
        DeclineActiveRenewalAsync(StoreSubscription active, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(active.MpPreapprovalId))
            throw new InvalidOperationException("Active fixture needs MpPreapprovalId.");
        var decline = PlatformMp.SeedDeclinedPayment(active.MpPreapprovalId);
        _ = await PlatformMp.GetAuthorizedPaymentAsync(decline.Id, ct); // webhook-style fetch
        active.EnterPastDue(UtcNow, UtcNow);
        return (active, decline);
    }

    /// <summary>Matrix: signature failure — header that must be rejected.</summary>
    public string BadSignatureHeader(string dataId = "pay-1") =>
        PlatformWebhookSignature.FormatHeader("1234567890", "deadbeef");

    /// <summary>Matrix: valid HMAC accept (positive pair of reject tests).</summary>
    public string ValidSignatureHeader(string dataId, DateTimeOffset? signedAt = null)
    {
        var (ts, v1) = PlatformWebhookSignature.Sign(
            dataId, PlatformWebhookSecret, signedAt ?? Clock.GetUtcNow());
        return PlatformWebhookSignature.FormatHeader(ts, v1);
    }

    /// <summary>True when header verifies under current and/or previous secret (rotation).</summary>
    public bool VerifySignature(string header, string dataId) =>
        PlatformWebhookSignature.TryVerify(
            header,
            dataId,
            PreviousPlatformWebhookSecret is null
                ? [PlatformWebhookSecret]
                : [PlatformWebhookSecret, PreviousPlatformWebhookSecret],
            maxAge: TimeSpan.FromHours(24),
            now: Clock.GetUtcNow());

    /// <summary>
    /// Matrix: missed webhook + reconcile — seed approved payment without fetching,
    /// then list unfetched ids for the future Slice 3 reconcile job to apply once.
    /// </summary>
    public SandboxAuthorizedPaymentSnapshot SeedMissedApprovedPayment(string preapprovalId, decimal? amount = null) =>
        PlatformMp.SeedApprovedPayment(preapprovalId, amount);

    public IReadOnlyList<SandboxAuthorizedPaymentSnapshot> UnfetchedForReconcile(string preapprovalId) =>
        PlatformMp.ListUnfetchedPayments(preapprovalId);

    /// <summary>Drive domain gap clocks at the harness clock (trial 7/14/90 or PastDue 15/30/90).</summary>
    public IReadOnlyList<StoreSubscriptionEvent> TickGapClocks(StoreSubscription sub) =>
        BillingSandboxFixtures.DriveGapClocks(sub, UtcNow, Options);
}
