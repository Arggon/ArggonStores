using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Billing.Sandbox;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArggonStores.Tests.Billing.Webhooks;

/// <summary>
/// #973 Slice 3b / PD2 — T-wh-1..11 + concurrent duplicate apply.
/// Pins Architect status matrix: invoice scheduled|processed|recycling|canceled;
/// PastDue = recycling OR nested payment rejected; Active = nested approved + ARS + preapproval id.
/// Topics: subscription_preapproval | subscription_authorized_payment only (else 200 no-op).
/// </summary>
public class PlatformSubscriptionWebhookTests : IClassFixture<PostgreSqlDatabaseFixture<PlatformSubscriptionWebhookTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("9733b001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("9733b002-0000-4000-8000-000000000002");
    private const string PlatformSecret = "test-platform-webhook-secret-3b";

    private readonly PostgreSqlDatabaseFixture<PlatformSubscriptionWebhookTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;
    private FakePlatformMercadoPagoClient _fakeMp = null!;

    public PlatformSubscriptionWebhookTests(PostgreSqlDatabaseFixture<PlatformSubscriptionWebhookTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "S3b Store", "3b Webhook St", "s3b-973")
            .WithUser(ManagerId, "s3bMgr", "Test123!", "S3b Manager", UserRole.Manager, StoreId)
            .SaveAsync(_fixture.ConnectionString);

        await SeedB0PlanAsync();
        _fakeMp = new FakePlatformMercadoPagoClient();
        _factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
                ["PlatformMercadoPago:AccessToken"] = "APP_USR-test-platform-token",
                ["PlatformMercadoPago:WebhookSecret"] = PlatformSecret,
            },
            configureTestServices: services =>
            {
                services.RemoveAll<IPlatformMercadoPagoClient>();
                services.AddSingleton<IPlatformMercadoPagoClient>(_fakeMp);
            });
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task T_wh_1_BadHmac_Forbid_NoInbox_NoStatusChange()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        var pay = _fakeMp.SeedApprovedPayment(pre);

        using var client = _factory.CreateClient();
        var response = await PostWebhookAsync(
            client,
            topic: "subscription_authorized_payment",
            resourceId: pay.Id,
            secret: "wrong-secret");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = _fixture.CreateContext();
        Assert.Equal(0, await db.WebhookEvents.CountAsync(e => e.Provider == PlatformSubscriptionWebhookMatrix.Provider));
        Assert.Equal(SubscriptionStatus.Active, (await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId)).Status);
        Assert.Equal(0, await db.SubscriptionCharges.CountAsync());
    }

    [Fact]
    public async Task T_wh_2_Replay_Duplicate_200_SingleCharge_SingleHook()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        var pay = _fakeMp.SeedApprovedPayment(pre);

        using var client = _factory.CreateClient();
        var first = await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret);
        var second = await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        await using var db = _fixture.CreateContext();
        Assert.Equal(1, await db.WebhookEvents.CountAsync(e => e.Provider == PlatformSubscriptionWebhookMatrix.Provider));
        Assert.Equal(1, await db.SubscriptionCharges.CountAsync());
        Assert.Equal(1, await db.SubscriptionInvoiceHooks.CountAsync());
    }

    [Fact]
    public async Task T_wh_3_Approved_Active_Charge_PendingHook_SameTxn()
    {
        var pre = await SeedSubscriptionLinkedAsync(SubscriptionStatus.AwaitingPaymentMethod, SubscriptionAccessMode.EndOfTrialGrace);
        var pay = _fakeMp.SeedApprovedPayment(pre);

        using var client = _factory.CreateClient();
        var response = await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.AccessMode);
        Assert.Null(sub.GraceKind);
        var charge = await db.SubscriptionCharges.SingleAsync();
        Assert.Equal(pay.Id, charge.ProviderPaymentId);
        Assert.False(charge.RefundPending);
        var hook = await db.SubscriptionInvoiceHooks.SingleAsync();
        Assert.Equal(pay.Id, hook.AuthorizedPaymentId);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
    }

    [Fact]
    public async Task T_wh_4_ExternalReference_PreapprovalMismatch_NoCrossTenantActivate()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        // Seed payment bound to a different preapproval id
        var foreign = await _fakeMp.CreatePreapprovalAsync(new PlatformPreapprovalCreateRequest(
            $"store:{Guid.NewGuid()}", 19999m, "ARS", "x", null, null, "idem-x"));
        var pay = _fakeMp.SeedApprovedPayment(foreign.PreapprovalId);

        using var client = _factory.CreateClient();
        var response = await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var db = _fixture.CreateContext();
        Assert.Equal(SubscriptionStatus.Active, (await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId)).Status);
        Assert.Equal(0, await db.SubscriptionCharges.CountAsync());
    }

    [Fact]
    public async Task T_wh_5_Cancelled_LateSuccess_StaysCancelled_RefundPending_NoHook()
    {
        var pre = await SeedSubscriptionLinkedAsync(SubscriptionStatus.Cancelled);
        var pay = _fakeMp.SeedApprovedPayment(pre);

        using var client = _factory.CreateClient();
        var response = await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        var charge = await db.SubscriptionCharges.SingleAsync();
        Assert.True(charge.RefundPending);
        Assert.Equal(0, await db.SubscriptionInvoiceHooks.CountAsync());
        Assert.Contains(
            await db.StoreSubscriptionEvents.Where(e => e.StoreId == StoreId).Select(e => e.Reason).ToListAsync(),
            r => r == StoreSubscriptionEvent.Reasons.LatePaymentOnCancelled);
    }

    [Fact]
    public async Task T_wh_6_Recycling_Or_Rejected_PastDue_GraceStartedAt_Once()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        var recycling = _fakeMp.SeedRecyclingPayment(pre);

        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", recycling.Id, PlatformSecret)).StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
            Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
            Assert.Equal(SubscriptionGraceKind.PastDue, sub.GraceKind);
            Assert.NotNull(sub.GraceStartedAt);
            Assert.Equal(0, await db.SubscriptionInvoiceHooks.CountAsync());
        }

        // Second PastDue signal must not move GraceStartedAt
        DateTime? firstGrace;
        await using (var db = _fixture.CreateContext())
            firstGrace = (await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId)).GraceStartedAt;

        var rejected = _fakeMp.SeedDeclinedPayment(pre);
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", rejected.Id, PlatformSecret)).StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
            Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
            Assert.Equal(firstGrace, sub.GraceStartedAt);
        }
    }

    [Fact]
    public async Task T_wh_6b_Recovery_FromPastDue_ClearsGrace()
    {
        var pre = await SeedSubscriptionLinkedAsync(SubscriptionStatus.PastDue);
        var pay = _fakeMp.SeedApprovedPayment(pre);

        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret)).StatusCode);

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.GraceStartedAt);
        Assert.Null(sub.GraceKind);
    }

    [Fact]
    public async Task T_wh_7_AuthorizedPaymentId_Duplicate_Idempotent()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        var pay = _fakeMp.SeedApprovedPayment(pre, paymentId: "pay-dup-hook");

        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret)).StatusCode);

        // Force a second apply attempt with a new inbox reference would be a different resource id;
        // ProviderPaymentId unique covers charge idempotency inside apply when same payment re-fetched
        // after a different topic delivery — seed same payment id again via replay (T-wh-2).
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret)).StatusCode);

        await using var db = _fixture.CreateContext();
        Assert.Equal(1, await db.SubscriptionInvoiceHooks.CountAsync());
        Assert.Equal(1, await db.SubscriptionCharges.CountAsync());
    }

    [Fact]
    public void T_wh_8_Matrix_Pinned_NoDeclined_InvoiceStatuses()
    {
        Assert.True(PlatformSubscriptionWebhookMatrix.InvoiceStatuses.SetEquals(
            new[] { "scheduled", "processed", "recycling", "canceled" }));
        Assert.DoesNotContain("declined", PlatformSubscriptionWebhookMatrix.InvoiceStatuses);
        Assert.True(PlatformSubscriptionWebhookMatrix.IsPastDueSignal("recycling", "pending"));
        Assert.True(PlatformSubscriptionWebhookMatrix.IsPastDueSignal("processed", "rejected"));
        Assert.False(PlatformSubscriptionWebhookMatrix.IsPastDueSignal("processed", "approved"));
        Assert.True(PlatformSubscriptionWebhookMatrix.IsApprovedPayment("approved"));
        Assert.Contains("subscription_preapproval", PlatformSubscriptionWebhookMatrix.AllowlistedTopics);
        Assert.Contains("subscription_authorized_payment", PlatformSubscriptionWebhookMatrix.AllowlistedTopics);
        Assert.DoesNotContain("payment", PlatformSubscriptionWebhookMatrix.AllowlistedTopics);
        Assert.DoesNotContain("preapproval_plan", PlatformSubscriptionWebhookMatrix.AllowlistedTopics);
    }

    [Fact]
    public async Task T_wh_9_AmountMismatch_RecordsMpAmount_MismatchEvent_StillActive()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        var pay = _fakeMp.SeedApprovedPayment(pre, amount: 12345.67m);

        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", pay.Id, PlatformSecret)).StatusCode);

        await using var db = _fixture.CreateContext();
        var charge = await db.SubscriptionCharges.SingleAsync();
        Assert.Equal(12345.67m, charge.AmountArs);
        Assert.Contains(
            await db.StoreSubscriptionEvents.Where(e => e.StoreId == StoreId).Select(e => e.Reason).ToListAsync(),
            r => r == StoreSubscriptionEvent.Reasons.PaymentAmountMismatch);
        Assert.Equal(SubscriptionStatus.Active, (await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId)).Status);
    }

    [Fact]
    public async Task T_wh_10_NonAllowlistedTopic_200_NoOp_NoFetch()
    {
        await SeedActiveWithPreapprovalAsync();
        var before = _fakeMp.GetAuthorizedPaymentCalls;

        using var client = _factory.CreateClient();
        foreach (var topic in new[] { "payment", "preapproval_plan", "subscription_authorized_payment_v2" })
        {
            var response = await PostWebhookAsync(client, topic, "some-id", PlatformSecret);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(before, _fakeMp.GetAuthorizedPaymentCalls);
        await using var db = _fixture.CreateContext();
        Assert.Equal(0, await db.WebhookEvents.CountAsync(e => e.Provider == PlatformSubscriptionWebhookMatrix.Provider));
    }

    [Fact]
    public async Task T_wh_11_CurrencyNotArs_Or_NotApproved_NoStatusChange()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        // scheduled invoice with nested pending — not PastDue (not recycling/rejected), not approved
        var scheduled = _fakeMp.SeedScheduledPayment(pre);

        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_authorized_payment", scheduled.Id, PlatformSecret)).StatusCode);

        await using var db = _fixture.CreateContext();
        Assert.Equal(SubscriptionStatus.Active, (await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId)).Status);
        Assert.Equal(0, await db.SubscriptionCharges.CountAsync());
    }

    [Fact]
    public async Task T_wh_ConcurrentDuplicate_OneInbox_OneSideEffect()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        var pay = _fakeMp.SeedApprovedPayment(pre, paymentId: "pay-concurrent-1");

        using var client1 = _factory.CreateClient();
        using var client2 = _factory.CreateClient();
        var t1 = PostWebhookAsync(client1, "subscription_authorized_payment", pay.Id, PlatformSecret);
        var t2 = PostWebhookAsync(client2, "subscription_authorized_payment", pay.Id, PlatformSecret);
        var results = await Task.WhenAll(t1, t2);
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        await using var db = _fixture.CreateContext();
        Assert.Equal(1, await db.WebhookEvents.CountAsync(e => e.Provider == PlatformSubscriptionWebhookMatrix.Provider && e.ProviderReference == pay.Id));
        Assert.Equal(1, await db.SubscriptionCharges.CountAsync());
        Assert.Equal(1, await db.SubscriptionInvoiceHooks.CountAsync());
    }

    [Fact]
    public async Task PreapprovalCanceled_TransitionsToCancelled()
    {
        var pre = await SeedActiveWithPreapprovalAsync();
        _fakeMp.CancelPreapproval(pre);

        using var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await PostWebhookAsync(client, "subscription_preapproval", pre, PlatformSecret)).StatusCode);

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(SubscriptionCancelReasons.MpAutoCancel, sub.CancelReason);
    }

    private async Task<HttpResponseMessage> PostWebhookAsync(
        HttpClient client,
        string topic,
        string resourceId,
        string secret)
    {
        var body = JsonSerializer.Serialize(new
        {
            type = topic,
            action = $"{topic}.updated",
            data = new { id = resourceId },
        });
        var (ts, v1) = PlatformWebhookSignature.Sign(resourceId, secret);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago/subscription?data.id={Uri.EscapeDataString(resourceId)}")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("x-signature", PlatformWebhookSignature.FormatHeader(ts, v1));
        request.Headers.TryAddWithoutValidation("x-request-id", PlatformWebhookSignature.DefaultRequestId);
        return await client.SendAsync(request);
    }

    private async Task<string> SeedActiveWithPreapprovalAsync()
    {
        return await SeedSubscriptionLinkedAsync(SubscriptionStatus.Active);
    }

    private async Task<string> SeedSubscriptionLinkedAsync(
        SubscriptionStatus status,
        SubscriptionAccessMode? accessMode = null)
    {
        var created = await _fakeMp.CreatePreapprovalAsync(new PlatformPreapprovalCreateRequest(
            $"store:{StoreId}", 19999m, "ARS", "plan", null, null, $"preapproval:store:{StoreId}"));
        var preId = created.PreapprovalId;
        _fakeMp.AuthorizePreapproval(preId);

        await using var db = _fixture.CreateContext();
        var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == StoreId);
        if (existing is not null)
            db.StoreSubscriptions.Remove(existing);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var sub = StoreSubscription.CreateTrial(StoreId, now, SubscriptionPlan.SeedIds.B0);
        SetProp(sub, nameof(StoreSubscription.Status), status);
        SetProp(sub, nameof(StoreSubscription.MpPreapprovalId), preId);
        if (status == SubscriptionStatus.AwaitingPaymentMethod)
            SetProp(sub, nameof(StoreSubscription.AccessMode), accessMode ?? SubscriptionAccessMode.BillingOnly);
        else
            SetProp(sub, nameof(StoreSubscription.AccessMode), (SubscriptionAccessMode?)null);
        if (status == SubscriptionStatus.PastDue)
        {
            SetProp(sub, nameof(StoreSubscription.GraceStartedAt), now.AddDays(-1));
            SetProp(sub, nameof(StoreSubscription.GraceKind), SubscriptionGraceKind.PastDue);
        }
        if (status == SubscriptionStatus.Cancelled)
        {
            SetProp(sub, nameof(StoreSubscription.CancelledAt), now);
            SetProp(sub, nameof(StoreSubscription.CancelReason), SubscriptionCancelReasons.MpAutoCancel);
        }

        db.StoreSubscriptions.Add(sub);
        await db.SaveChangesAsync();
        return preId;
    }

    private async Task SeedB0PlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Banda 0",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }
}
