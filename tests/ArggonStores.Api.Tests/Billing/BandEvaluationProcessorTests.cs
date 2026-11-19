using System.Reflection;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing;

public class BandEvaluationProcessorTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly DateTime SeedNow = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<SubscriptionPlan> SeedPlans() =>
    [
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m, true, SeedNow),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B1, "B1", "Comercio", 44999.00m, 1_500_001m, 5_000_001m, true, SeedNow),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B2, "B2", "Pro", 99999.00m, 5_000_001m, 15_000_001m, true, SeedNow),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B3, "B3", "Empresa", 199999.00m, 15_000_001m, 40_000_001m, true, SeedNow),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B4, "B4", "Empresa+", 349999.00m, 40_000_001m, null, false, SeedNow),
    ];

    private static StoreSubscription ActiveWithPreapproval(DateTime now, string preId)
    {
        var sub = StoreSubscription.CreateTrial(StoreId, now.AddDays(-120), SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        sub.LinkMpPreapproval(preId, sub.TrialEndsAt.AddHours(1));
        sub.TransitionToActiveClearingAccessMode(sub.TrialEndsAt.AddDays(1));
        sub.RefreshCurrentPeriod(now, now.AddDays(-5), now.AddDays(25));
        return sub;
    }

    [Fact]
    public void ResolveUpgradeEffectiveAt_UsesFirstPeriodEndOnOrAfterNoticeFloor()
    {
        var now = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var sub = ActiveWithPreapproval(now, "pre-1");
        // period end = now+25; notice floor = now+15 → effective = period end
        var effective = BandEvaluationProcessor.ResolveUpgradeEffectiveAt(sub, now, noticeDays: 15);
        Assert.Equal(now.AddDays(25), effective);

        // period end before floor → walk months
        sub.RefreshCurrentPeriod(now, now.AddDays(-20), now.AddDays(10));
        effective = BandEvaluationProcessor.ResolveUpgradeEffectiveAt(sub, now, noticeDays: 15);
        Assert.Equal(now.AddDays(10).AddMonths(1), effective);
    }

    [Fact]
    public async Task Reconcile_BindMismatch_NoPut_NoAmountAudit()
    {
        var fx = CreateFixture(mpExternalReference: "store:OTHER");
        fx.Mp.SetAmount(fx.PreId, 1m);

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(0, fx.Mp.UpdateCalls);
        Assert.DoesNotContain(fx.Events, e =>
            e.Reason is StoreSubscriptionEvent.Reasons.MpAmountUpdated
                or StoreSubscriptionEvent.Reasons.MpAmountReconciled);
    }

    [Fact]
    public async Task Reconcile_BindMatch_PutsWithStableIdempotencyKey()
    {
        var fx = CreateFixture();
        fx.Mp.SetAmount(fx.PreId, 1m);

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(1, fx.Mp.UpdateCalls);
        var expected = BandGmvMath.AmountPutIdempotencyKey(
            StoreId, fx.PreId, fx.B0Amount, SubscriptionPlan.SeedIds.B0);
        Assert.Equal(expected, Assert.Single(fx.Mp.IdempotencyKeys));
        Assert.Contains(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconciled);
    }

    [Fact]
    public async Task Reconcile_Permanent4xx_NoRetry_ExhaustEvent()
    {
        var fx = CreateFixture();
        fx.Mp.SetAmount(fx.PreId, 1m);
        fx.Mp.NextFault = new PlatformMercadoPagoRequestException("nope", statusCode: 400);

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(1, fx.Mp.UpdateCalls);
        var exhausted = Assert.Single(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted);
        Assert.Contains("cause=permanent_4xx", exhausted.PayloadDigest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconcile_Upstream5xx_RetriesThenExhausts()
    {
        var fx = CreateFixture(maxAttempts: 2);
        fx.Mp.SetAmount(fx.PreId, 1m);
        fx.Mp.FailNext = 2;

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(2, fx.Mp.UpdateCalls);
        var exhausted = Assert.Single(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted);
        Assert.Contains("cause=upstream_exhausted", exhausted.PayloadDigest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconcile_UnclassifiedFaultAfterPut_NoRetry_Exhausts()
    {
        var fx = CreateFixture(maxAttempts: 3);
        fx.Mp.SetAmount(fx.PreId, 1m);
        fx.Mp.NextFault = new InvalidOperationException("db-after-put");

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        // Architect H1: unclassified faults must not retry (would re-PUT after a success).
        Assert.Equal(1, fx.Mp.UpdateCalls);
        var exhausted = Assert.Single(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted);
        Assert.Contains("cause=unclassified", exhausted.PayloadDigest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShortHistory_SuppressesBandChange()
    {
        var fx = CreateFixture(daysCovered: 30);
        fx.Volume.Snapshot = fx.Volume.Snapshot! with
        {
            Gmv30DayEquivalentArs = 5_000_000m,
            Gmv90Ars = 15_000_000m,
            DaysCovered = 30
        };

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Null(fx.Sub.PendingPlanId);
        Assert.Null(fx.Sub.BandNoticeSentAt);
    }

    [Fact]
    public async Task B4Clamp_SuggestedStaysB4_AuditAndEnterpriseMetricEvent()
    {
        var fx = CreateFixture(daysCovered: 90);
        fx.Volume.Snapshot = fx.Volume.Snapshot! with
        {
            Gmv30DayEquivalentArs = 50_000_000m,
            Gmv90Ars = 150_000_000m,
            DaysCovered = 90
        };

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(SubscriptionPlan.SeedIds.B4, fx.Sub.SuggestedPlanId);
        Assert.Contains(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.BandB4Clamped);
        Assert.Contains(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold);
        Assert.Equal(SubscriptionPlan.SeedIds.B3, fx.Sub.PendingPlanId);
    }

    [Fact]
    public async Task Apply_BindMismatch_NoPut_NoAmountAudit()
    {
        var fx = CreateFixture(mpExternalReference: "store:OTHER", daysCovered: 90);
        // Due pending band apply → PutAndAuditAsync on apply path.
        NoticeDuePending(fx.Sub, SubscriptionPlan.SeedIds.B1, fx.Now.AddDays(-1));

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(0, fx.Mp.UpdateCalls);
        Assert.DoesNotContain(fx.Events, e =>
            e.Reason is StoreSubscriptionEvent.Reasons.MpAmountUpdated
                or StoreSubscriptionEvent.Reasons.MpAmountReconciled);
        Assert.Equal(SubscriptionPlan.SeedIds.B1, fx.Sub.PlanId); // apply still committed locally
    }

    [Fact]
    public async Task Apply_EmptyLocalExternalReference_NoPut()
    {
        var fx = CreateFixture(daysCovered: 90);
        SetProp(fx.Sub, nameof(StoreSubscription.ExternalReference), "   ");
        NoticeDuePending(fx.Sub, SubscriptionPlan.SeedIds.B1, fx.Now.AddDays(-1));

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(0, fx.Mp.UpdateCalls);
    }

    [Fact]
    public async Task Reconcile_EmptyRemoteExternalReference_NoPut()
    {
        var fx = CreateFixture();
        fx.Mp.SetAmount(fx.PreId, 1m);
        fx.Mp.SetExternalReference(fx.PreId, " ");

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(0, fx.Mp.UpdateCalls);
        Assert.DoesNotContain(fx.Events, e =>
            e.Reason is StoreSubscriptionEvent.Reasons.MpAmountUpdated
                or StoreSubscriptionEvent.Reasons.MpAmountReconciled);
    }

    [Fact]
    public async Task Put_CasAbort_WhenPlanChanged_NoPut()
    {
        var fx = CreateFixture();
        fx.Mp.SetAmount(fx.PreId, 1m);
        fx.Mp.OnGet = () =>
        {
            // Mutate plan between reconcile snapshot and CAS re-read inside PutAndAuditAsync.
            SetProp(fx.Sub, nameof(StoreSubscription.PlanId), SubscriptionPlan.SeedIds.B1);
        };

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(0, fx.Mp.UpdateCalls);
        Assert.DoesNotContain(fx.Events, e =>
            e.Reason is StoreSubscriptionEvent.Reasons.MpAmountUpdated
                or StoreSubscriptionEvent.Reasons.MpAmountReconciled);
    }

    [Fact]
    public async Task Reconcile_429_BackoffUsesRateLimitedDelay()
    {
        var now = new DateTime(2026, 6, 15, 15, 0, 0, DateTimeKind.Utc);
        var time = new RecordingTimeProvider(new DateTimeOffset(now));
        var events = new List<StoreSubscriptionEvent>();
        var preId = "preapproval-bind-1";
        var sub = ActiveWithPreapproval(now, preId);
        var plans = SeedPlans().ToDictionary(p => p.Id);
        var mp = new FakeMp(sub.ExternalReference);
        mp.Seed(preId, plans[SubscriptionPlan.SeedIds.B0].AmountArs);
        mp.SetAmount(preId, 1m);
        mp.FailNextRateLimited = 1;
        mp.FailNext = 1; // second attempt also fails upstream so we observe the delay then exhaust
        var volume = new FakeVol
        {
            Snapshot = new StoreVolumeSnapshot(
                0m, 0m, now.AddDays(-90), now,
                DateOnly.FromDateTime(now.AddDays(-90)), DateOnly.FromDateTime(now.AddDays(-1)),
                90)
        };
        var processor = new BandEvaluationProcessor(
            Options.Create(new BillingOptions
            {
                SubscriptionsEnabled = true,
                GmvWindowDays = 90,
                BandUpgradeNoticeDays = 15,
                BandDowngradeCycles = 2,
                BandAmountReconcileMaxAttempts = 2,
            }),
            new FakeSubRepo(sub, events),
            new FakePlanRepo(plans),
            new FakeCatalog(plans.Values.ToList()),
            volume,
            mp,
            new FakeUow(),
            new FakeAccessCache(),
            time,
            NullLogger<BandEvaluationProcessor>.Instance);

        await processor.ProcessStoreAsync(StoreId, now);

        Assert.Equal(2, mp.UpdateCalls);
        Assert.Contains(TimeSpan.FromMilliseconds(500), time.Delays); // 500 * attempt^2 for attempt 1
        var exhausted = Assert.Single(events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted);
        Assert.Contains("cause=upstream_exhausted", exhausted.PayloadDigest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B4Clamp_EmitsOnlyOnEntry_NotWhenArtWindowRollsWhileStillB4()
    {
        var fx = CreateFixture(daysCovered: 90);
        // Override path resolves ART windows from asOfUtc, so +1 day rolls Period/Window
        // and RecordVolumeSnapshot returns a volumeEvt even though SuggestedPlanId stays B4.
        fx.Processor.SetTestVolumeOverrideArs(50_000_000m);

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);
        Assert.Equal(SubscriptionPlan.SeedIds.B4, fx.Sub.SuggestedPlanId);
        Assert.Equal(1, fx.Events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.BandB4Clamped));
        Assert.Equal(1, fx.Events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold));

        fx.Events.Clear();
        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now.AddDays(1));
        Assert.Equal(SubscriptionPlan.SeedIds.B4, fx.Sub.SuggestedPlanId);
        Assert.Contains(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.VolumeSnapshotChanged);
        Assert.DoesNotContain(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.BandB4Clamped);
        Assert.DoesNotContain(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold);
    }

    [Fact]
    public async Task B4Clamp_EmitsAgain_WhenLeavingB4AndReEntering()
    {
        var fx = CreateFixture(daysCovered: 90);
        fx.Processor.SetTestVolumeOverrideArs(50_000_000m);

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);
        Assert.Equal(SubscriptionPlan.SeedIds.B4, fx.Sub.SuggestedPlanId);
        Assert.Equal(1, fx.Events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.BandB4Clamped));
        Assert.Equal(1, fx.Events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold));

        fx.Events.Clear();
        // B3 range (15_000_001 .. 40_000_001): leaving B4 must clear SuggestedPlanId.
        fx.Processor.SetTestVolumeOverrideArs(20_000_000m);
        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now.AddDays(1));
        Assert.Equal(SubscriptionPlan.SeedIds.B3, fx.Sub.SuggestedPlanId);
        Assert.DoesNotContain(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.BandB4Clamped);
        Assert.DoesNotContain(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold);

        fx.Events.Clear();
        fx.Processor.SetTestVolumeOverrideArs(50_000_000m);
        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now.AddDays(2));
        Assert.Equal(SubscriptionPlan.SeedIds.B4, fx.Sub.SuggestedPlanId);
        Assert.Equal(1, fx.Events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.BandB4Clamped));
        Assert.Equal(1, fx.Events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.BandEnterpriseThreshold));
    }

    [Fact]
    public async Task Reconcile_TransportFault_RetriesThenExhausts()
    {
        var fx = CreateFixture(maxAttempts: 2);
        fx.Mp.SetAmount(fx.PreId, 1m);
        fx.Mp.FailNextTransport = 2;

        await fx.Processor.ProcessStoreAsync(StoreId, fx.Now);

        Assert.Equal(2, fx.Mp.UpdateCalls);
        var exhausted = Assert.Single(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted);
        Assert.Contains("cause=upstream_exhausted", exhausted.PayloadDigest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reconcile_CallerCancel_DoesNotRecordExhausted()
    {
        var fx = CreateFixture(maxAttempts: 3);
        fx.Mp.SetAmount(fx.PreId, 1m);
        using var cts = new CancellationTokenSource();
        // Cancel on the PUT, then throw a NON-cancel fault. The catch-all must not
        // persist MpAmountReconcileExhausted when the caller token is already cancelled.
        fx.Mp.OnUpdate = () => cts.Cancel();
        fx.Mp.NextFault = new InvalidOperationException("db-after-put");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fx.Processor.ProcessStoreAsync(StoreId, fx.Now, cts.Token));

        Assert.Equal(1, fx.Mp.UpdateCalls);
        Assert.DoesNotContain(fx.Events, e => e.Reason == StoreSubscriptionEvent.Reasons.MpAmountReconcileExhausted);
    }

    private static void NoticeDuePending(StoreSubscription sub, Guid pendingPlanId, DateTime effectiveAtUtc)
    {
        var notice = effectiveAtUtc.AddDays(-20);
        var evt = sub.NoticeHigherBand(pendingPlanId, notice, effectiveAtUtc);
        Assert.NotNull(evt);
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = typeof(StoreSubscription).GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private sealed record Fx(
        BandEvaluationProcessor Processor,
        FakeMp Mp,
        StoreSubscription Sub,
        string PreId,
        decimal B0Amount,
        DateTime Now,
        List<StoreSubscriptionEvent> Events,
        FakeVol Volume);

    private static Fx CreateFixture(
        string? mpExternalReference = null,
        int maxAttempts = 2,
        int daysCovered = 90)
    {
        var now = new DateTime(2026, 6, 15, 15, 0, 0, DateTimeKind.Utc);
        var time = new ImmediateDelayTimeProvider(new DateTimeOffset(now));
        var events = new List<StoreSubscriptionEvent>();
        var preId = "preapproval-bind-1";
        var sub = ActiveWithPreapproval(now, preId);
        var plans = SeedPlans().ToDictionary(p => p.Id);
        var mp = new FakeMp(mpExternalReference ?? sub.ExternalReference);
        mp.Seed(preId, plans[SubscriptionPlan.SeedIds.B0].AmountArs);
        var volume = new FakeVol
        {
            Snapshot = new StoreVolumeSnapshot(
                0m, 0m, now.AddDays(-90), now,
                DateOnly.FromDateTime(now.AddDays(-90)), DateOnly.FromDateTime(now.AddDays(-1)),
                daysCovered)
        };
        var processor = new BandEvaluationProcessor(
            Options.Create(new BillingOptions
            {
                SubscriptionsEnabled = true,
                GmvWindowDays = 90,
                BandUpgradeNoticeDays = 15,
                BandDowngradeCycles = 2,
                BandAmountReconcileMaxAttempts = maxAttempts,
            }),
            new FakeSubRepo(sub, events),
            new FakePlanRepo(plans),
            new FakeCatalog(plans.Values.ToList()),
            volume,
            mp,
            new FakeUow(),
            new FakeAccessCache(),
            time,
            NullLogger<BandEvaluationProcessor>.Instance);
        return new Fx(processor, mp, sub, preId, plans[SubscriptionPlan.SeedIds.B0].AmountArs, now, events, volume);
    }


    /// <summary>Completes Task.Delay immediately so reconcile backoff does not hang under FakeTimeProvider.</summary>
    private sealed class ImmediateDelayTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;
        public ImmediateDelayTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            callback(state);
            return new NoopTimer();
        }
        private sealed class NoopTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    /// <summary>Records Delay due-times while completing them immediately (Architect H4).</summary>
    private sealed class RecordingTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;
        public List<TimeSpan> Delays { get; } = new();
        public RecordingTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime != Timeout.InfiniteTimeSpan && dueTime > TimeSpan.Zero)
                Delays.Add(dueTime);
            callback(state);
            return new NoopTimer();
        }
        private sealed class NoopTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class FakeVol : IStoreVolumeSnapshotSource
    {
        public StoreVolumeSnapshot? Snapshot { get; set; }
        public Task<StoreVolumeSnapshot> GetTrailingGmvAsync(Guid storeId, DateTime asOfUtc, int windowDays, CancellationToken cancellationToken = default)
            => Task.FromResult(Snapshot!);
    }

    private sealed class FakeMp : IPlatformMercadoPagoClient
    {
        private readonly string _defaultRef;
        private readonly Dictionary<string, PlatformPreapprovalSnapshot> _pre = new(StringComparer.Ordinal);
        public int UpdateCalls { get; private set; }
        public List<string> IdempotencyKeys { get; } = new();
        public int FailNext { get; set; }
        public int FailNextRateLimited { get; set; }
        public int FailNextTransport { get; set; }
        public Exception? NextFault { get; set; }
        public Action? OnGet { get; set; }
        public Action? OnUpdate { get; set; }
        public FakeMp(string defaultRef) => _defaultRef = defaultRef;
        public void Seed(string id, decimal amount) =>
            _pre[id] = new PlatformPreapprovalSnapshot { Id = id, Status = "authorized", ExternalReference = _defaultRef, AutoRecurringAmount = amount };
        public void SetAmount(string id, decimal amount)
        {
            var s = _pre[id];
            _pre[id] = new PlatformPreapprovalSnapshot { Id = s.Id, Status = s.Status, ExternalReference = s.ExternalReference, AutoRecurringAmount = amount };
        }
        public void SetExternalReference(string id, string externalReference)
        {
            var s = _pre[id];
            _pre[id] = new PlatformPreapprovalSnapshot { Id = s.Id, Status = s.Status, ExternalReference = externalReference, AutoRecurringAmount = s.AutoRecurringAmount };
        }
        public Task<PlatformPreapprovalCreateResult> CreatePreapprovalAsync(PlatformPreapprovalCreateRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<PlatformPreapprovalGetResult> GetPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OnGet?.Invoke();
            return Task.FromResult<PlatformPreapprovalGetResult>(
                _pre.TryGetValue(preapprovalId, out var s)
                    ? new PlatformPreapprovalGetResult.Found(s)
                    : PlatformPreapprovalGetResult.NotFound.Instance);
        }
        public Task<PlatformPaymentSnapshot?> GetAuthorizedPaymentAsync(string paymentId, CancellationToken cancellationToken = default) => Task.FromResult<PlatformPaymentSnapshot?>(null);
        public Task<PlatformPreapprovalSnapshot> UpdatePreapprovalAmountAsync(string preapprovalId, decimal amountArs, string idempotencyKey, CancellationToken cancellationToken = default)
        {
            OnUpdate?.Invoke();
            UpdateCalls++;
            IdempotencyKeys.Add(idempotencyKey);
            if (NextFault is { } f) { NextFault = null; throw f; }
            cancellationToken.ThrowIfCancellationRequested();
            if (FailNextRateLimited > 0)
            {
                FailNextRateLimited--;
                throw new PlatformMercadoPagoUpstreamException("rate", 429, rateLimited: true);
            }
            if (FailNextTransport > 0)
            {
                FailNextTransport--;
                throw new PlatformMercadoPagoUpstreamException(
                    "Mercado Pago transport or timeout failure.",
                    statusCode: null,
                    rateLimited: false,
                    inner: new HttpRequestException("connection reset"));
            }
            if (FailNext > 0) { FailNext--; throw new PlatformMercadoPagoUpstreamException("boom", 503); }
            SetAmount(preapprovalId, amountArs);
            return Task.FromResult(_pre[preapprovalId]);
        }
        public Task<PlatformPreapprovalSnapshot> CancelPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<PlatformRefundResult> RefundPaymentAsync(string providerPaymentId, decimal? amountArs, string idempotencyKey, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class FakeSubRepo(StoreSubscription sub, List<StoreSubscriptionEvent> events) : IStoreSubscriptionRepository
    {
        public Task AddAsync(StoreSubscription subscription, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task AddEventAsync(StoreSubscriptionEvent subscriptionEvent, CancellationToken cancellationToken = default) { events.Add(subscriptionEvent); return Task.CompletedTask; }
        public Task<StoreSubscription?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default) => Task.FromResult(storeId == sub.StoreId ? sub : null);
        public Task<StoreSubscription?> GetTrackedByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default) => GetByStoreIdAsync(storeId, cancellationToken);
        public Task<StoreSubscription?> GetTrackedByStoreIdForUpdateAsync(Guid storeId, CancellationToken cancellationToken = default) => GetByStoreIdAsync(storeId, cancellationToken);
        public Task<IReadOnlyList<Guid>> ListStoreIdsForLifecycleSweepAsync(DateTime nowUtc, int reminderHorizonDays, Guid? afterStoreId, int take, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
        public Task<IReadOnlyList<Guid>> ListStoreIdsForBandSweepAsync(Guid? afterStoreId, int take, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
        public Task<bool> HasEventWithReasonAsync(Guid storeSubscriptionId, string reason, CancellationToken cancellationToken = default) => Task.FromResult(events.Any(e => e.StoreSubscriptionId == storeSubscriptionId && e.Reason == reason));
        public Task<bool> HasEventWithReasonAsync(Guid storeSubscriptionId, string reason, string? providerReference, CancellationToken cancellationToken = default) => Task.FromResult(events.Any(e => e.StoreSubscriptionId == storeSubscriptionId && e.Reason == reason && e.ProviderReference == providerReference));
        public Task<Guid?> FindStoreIdByMpPreapprovalIdAsync(string mpPreapprovalId, CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);
    }

    private sealed class FakePlanRepo(Dictionary<Guid, SubscriptionPlan> plans) : ISubscriptionPlanRepository
    {
        public Task<SubscriptionPlan?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) => Task.FromResult(plans.Values.FirstOrDefault(p => p.Code == code));
        public Task<SubscriptionPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(plans.TryGetValue(id, out var p) ? p : null);
        public Task<IReadOnlyList<SubscriptionPlan>> GetPublishedAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<SubscriptionPlan>>(plans.Values.Where(p => p.IsPublished).ToList());
    }

    private sealed class FakeCatalog(List<SubscriptionPlan> plans) : ISubscriptionPlanCatalog
    {
        public Task<SubscriptionPlan?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) => Task.FromResult(plans.FirstOrDefault(p => p.Code == code));
        public Task<IReadOnlyList<SubscriptionPlan>> GetPublishedAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<SubscriptionPlan>>(plans.Where(p => p.IsPublished).ToList());
        public SubscriptionPlan? MatchVolume(IReadOnlyList<SubscriptionPlan> published, decimal volumeArs) =>
            published.Where(p => p.IsPublished && p.MatchesVolume(volumeArs)).OrderByDescending(p => p.VolumeMinArs).FirstOrDefault();
    }

    private sealed class FakeUow : IUnitOfWork
    {
        public void ClearChangeTracker() { }
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class FakeAccessCache : IStoreSubscriptionAccessCache
    {
        public Task<StoreSubscriptionView?> GetAsync(Guid storeId, CancellationToken cancellationToken = default)
            => Task.FromResult<StoreSubscriptionView?>(null);
        public void Invalidate(Guid storeId) { }
    }
}
