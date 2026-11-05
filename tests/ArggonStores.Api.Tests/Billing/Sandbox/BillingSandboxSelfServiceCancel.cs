using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// #745 / 976c R3 — drive <see cref="RequestSelfServiceCancelHandler"/> against the
/// harness fake MP + in-memory request log / ledger (no live MP, #1090 style).
/// </summary>
public sealed class BillingSandboxSelfServiceCancel
{
    private readonly BillingSandboxHarness _harness;
    private readonly HarnessStoreSubscriptionRepository _subscriptions;
    private readonly HarnessCancellationRequestRepository _cancelRequests;
    private readonly HarnessConstanciaRepository _constancias;
    private readonly HarnessBillingLedger _ledger;
    private readonly RequestSelfServiceCancelHandler _handler;
    private readonly List<Guid> _invalidated = new();

    public BillingSandboxSelfServiceCancel(BillingSandboxHarness harness)
    {
        _harness = harness;
        _subscriptions = new HarnessStoreSubscriptionRepository();
        _cancelRequests = new HarnessCancellationRequestRepository();
        _ledger = new HarnessBillingLedger();

        var options = harness.Options;
        options.SubscriptionsEnabled = true;
        options.SelfServiceCancelEnabled = true;

        var cache = new HarnessAccessCache(_invalidated);
        _constancias = new HarnessConstanciaRepository();
        _handler = new RequestSelfServiceCancelHandler(
            Options.Create(options),
            _subscriptions,
            _cancelRequests,
            _constancias,
            new HarnessStoreRepository(),
            new PlaceholderConstanciaTemplateRenderer(),
            new NoOpConstanciaDelivery(),
            new NoOpConstanciaViewDelivery(),
            _ledger,
            harness.PlatformMp,
            cache,
            new HarnessUnitOfWork(),
            harness.Clock,
            NullLogger<RequestSelfServiceCancelHandler>.Instance);
    }

    public IReadOnlyList<SubscriptionCancellationRequest> RequestLog => _cancelRequests.Items;
    public IReadOnlyList<SubscriptionConstancia> Constancias => _constancias.Items;
    public IReadOnlyList<SubscriptionCharge> Charges => _ledger.Charges;
    public IReadOnlyList<Guid> InvalidatedStoreIds => _invalidated;
    public IReadOnlyList<StoreSubscriptionEvent> Events => _subscriptions.Events;

    public void Track(StoreSubscription sub) => _subscriptions.Track(sub);

    public void SeedApprovedCharge(StoreSubscription sub, string providerPaymentId, decimal amountArs = 19999m)
    {
        _ledger.Charges.Add(SubscriptionCharge.CreateApproved(
            sub.StoreId,
            sub.Id,
            sub.PlanId,
            amountArs,
            providerPaymentId,
            _harness.UtcNow));
    }

    public Task<RequestSelfServiceCancelResult> BajaAsync(
        Guid storeId,
        string? note = null,
        Guid? userId = null,
        CancellationToken ct = default) =>
        _handler.HandleAsync(
            new RequestSelfServiceCancelCommand
            {
                StoreId = storeId,
                RequestedByUserId = userId,
                Kind = SubscriptionCancelReasons.Baja,
                Note = note,
            },
            ct);

    public Task<RequestSelfServiceCancelResult> ArrepentimientoAsync(
        Guid storeId,
        string? note = null,
        Guid? userId = null,
        CancellationToken ct = default) =>
        _handler.HandleAsync(
            new RequestSelfServiceCancelCommand
            {
                StoreId = storeId,
                RequestedByUserId = userId,
                Kind = SubscriptionCancelReasons.Arrepentimiento,
                Note = note,
            },
            ct);

    private sealed class HarnessAccessCache(List<Guid> invalidated) : IStoreSubscriptionAccessCache
    {
        public Task<StoreSubscriptionView?> GetAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            Task.FromResult<StoreSubscriptionView?>(null);

        public void Invalidate(Guid storeId) => invalidated.Add(storeId);
    }

    private sealed class HarnessUnitOfWork : IUnitOfWork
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

    private sealed class HarnessStoreSubscriptionRepository : IStoreSubscriptionRepository
    {
        private StoreSubscription? _sub;
        public List<StoreSubscriptionEvent> Events { get; } = new();

        public void Track(StoreSubscription sub) => _sub = sub;

        public Task AddAsync(StoreSubscription subscription, CancellationToken cancellationToken = default)
        {
            _sub = subscription;
            return Task.CompletedTask;
        }

        public Task AddEventAsync(StoreSubscriptionEvent subscriptionEvent, CancellationToken cancellationToken = default)
        {
            Events.Add(subscriptionEvent);
            return Task.CompletedTask;
        }

        public Task<StoreSubscription?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_sub is { } s && s.StoreId == storeId ? s : null);

        public Task<StoreSubscription?> GetTrackedByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            GetByStoreIdAsync(storeId, cancellationToken);

        public Task<StoreSubscription?> GetTrackedByStoreIdForUpdateAsync(
            Guid storeId,
            CancellationToken cancellationToken = default) =>
            GetByStoreIdAsync(storeId, cancellationToken);

        public Task<IReadOnlyList<Guid>> ListStoreIdsForLifecycleSweepAsync(
            DateTime nowUtc,
            int reminderHorizonDays,
            Guid? afterStoreId,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());

        public Task<IReadOnlyList<Guid>> ListStoreIdsForBandSweepAsync(
            Guid? afterStoreId,
            int take,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());

        public Task<bool> HasEventWithReasonAsync(
            Guid storeSubscriptionId,
            string reason,
            CancellationToken cancellationToken = default) =>
            HasEventWithReasonAsync(storeSubscriptionId, reason, providerReference: null, cancellationToken);

        public Task<bool> HasEventWithReasonAsync(
            Guid storeSubscriptionId,
            string reason,
            string? providerReference,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Events.Any(e =>
                e.StoreSubscriptionId == storeSubscriptionId
                && e.Reason == reason
                && (providerReference is null || e.ProviderReference == providerReference)));

        public Task<Guid?> FindStoreIdByMpPreapprovalIdAsync(
            string mpPreapprovalId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                _sub is { } s && string.Equals(s.MpPreapprovalId, mpPreapprovalId, StringComparison.Ordinal)
                    ? s.StoreId
                    : (Guid?)null);
    }

    private sealed class HarnessCancellationRequestRepository : ISubscriptionCancellationRequestRepository
    {
        public List<SubscriptionCancellationRequest> Items { get; } = new();

        public Task AddAsync(SubscriptionCancellationRequest request, CancellationToken cancellationToken = default)
        {
            Items.Add(request);
            return Task.CompletedTask;
        }

        public Task<SubscriptionCancellationRequest?> FindLatestByStoreAndKindAsync(
            Guid storeId,
            string kind,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Items
                    .Where(r => r.StoreId == storeId && r.Kind == kind)
                    .OrderByDescending(r => r.RequestedAt)
                    .FirstOrDefault());
    }



    private sealed class HarnessStoreRepository : IStoreRepository
    {
        public Task AddAsync(Store entity, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Update(Store entity) { }
        public void Remove(Store entity) { }
        public Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<Store?>(null);
        public Task<List<Store>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<Store>());
        public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
        public Task<Store?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default) =>
            Task.FromResult<Store?>(null);
        public Task<bool> ExistsAnyAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class HarnessConstanciaRepository : ISubscriptionConstanciaRepository
    {
        public List<SubscriptionConstancia> Items { get; } = new();

        public Task AddAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
        {
            Items.Add(constancia);
            return Task.CompletedTask;
        }

        public Task<SubscriptionConstancia?> FindByCancellationRequestIdAsync(
            Guid cancellationRequestId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.CancellationRequestId == cancellationRequestId));

        public Task<SubscriptionConstancia?> FindByTramiteIdAsync(
            string tramiteId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.TramiteId == tramiteId));

        public Task<IReadOnlyList<SubscriptionConstancia>> ListByStoreIdAsync(
            Guid storeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SubscriptionConstancia>>(
                Items.Where(c => c.StoreId == storeId)
                    .OrderByDescending(c => c.CreatedAt)
                    .ThenByDescending(c => c.Id)
                    .ToList());

        public Task<SubscriptionConstancia?> FindByIdForStoreAsync(
            Guid id,
            Guid storeId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.Id == id && c.StoreId == storeId));

        public Task<IReadOnlyList<SubscriptionConstancia>> ListOverduePendingAsync(
            DateTime nowUtc,
            Guid? afterId,
            int take,
            CancellationToken cancellationToken = default)
        {
            // Pending = no Delivered delivery row; sandbox has none, so DueByAt alone.
            var q = Items.Where(c => c.DueByAt <= nowUtc);
            if (afterId is { } after)
                q = q.Where(c => c.Id > after);
            return Task.FromResult<IReadOnlyList<SubscriptionConstancia>>(
                q.OrderBy(c => c.Id).Take(take).ToList());
        }

        public Task<SubscriptionConstancia?> FindLatestArrepentimientoForSubscriptionAsync(
            Guid storeSubscriptionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Items
                    .Where(c => c.StoreSubscriptionId == storeSubscriptionId
                        && c.Kind == SubscriptionCancelReasons.Arrepentimiento)
                    .OrderByDescending(c => c.Version)
                    .ThenByDescending(c => c.CreatedAt)
                    .FirstOrDefault());

        public Task<int> GetMaxVersionForCancellationRequestAsync(
            Guid cancellationRequestId,
            CancellationToken cancellationToken = default)
        {
            var max = Items
                .Where(c => c.CancellationRequestId == cancellationRequestId)
                .Select(c => (int?)c.Version)
                .Max();
            return Task.FromResult(max ?? 0);
        }
    }

    private sealed class HarnessBillingLedger : ISubscriptionBillingLedger
    {
        public List<SubscriptionCharge> Charges { get; } = new();

        public Task<bool> ChargeExistsAsync(string providerPaymentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Charges.Any(c => c.ProviderPaymentId == providerPaymentId));

        public Task AddChargeAsync(SubscriptionCharge charge, CancellationToken cancellationToken = default)
        {
            Charges.Add(charge);
            return Task.CompletedTask;
        }

        public Task AddHookAsync(SubscriptionInvoiceHook hook, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<SubscriptionCharge>> ListApprovedChargesForSubscriptionAsync(
            Guid storeSubscriptionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SubscriptionCharge>>(
                Charges
                    .Where(c => c.StoreSubscriptionId == storeSubscriptionId && c.Status == "Approved")
                    .ToList());
    }
}

public static class BillingSandboxHarnessSelfServiceCancelExtensions
{
    /// <summary>#745 / 976c R3: active paid sub + authorized fake preapproval + cancel session.</summary>
    public static async Task<(
            StoreSubscription Sub,
            PlatformPreapprovalSnapshot Preapproval,
            BillingSandboxSelfServiceCancel Cancel)>
        StartR3CancelSessionAsync(
            this BillingSandboxHarness harness,
            decimal amountArs = 19999m,
            Guid? storeId = null,
            CancellationToken ct = default)
    {
        var trialStart = harness.UtcNow;
        var draft = BillingSandboxFixtures.Trial(trialStart, storeId);
        var created = await harness.PlatformMp.CreatePreapprovalAsync(
            new PlatformPreapprovalCreateRequest(
                draft.ExternalReference,
                amountArs,
                "ARS",
                Reason: "sandbox-r3",
                PayerEmail: null,
                BackUrl: null,
                IdempotencyKey: $"preapproval:{draft.ExternalReference}"),
            ct);
        var snap = harness.PlatformMp.AuthorizePreapproval(created.PreapprovalId);
        // periodStart = harness clock so AdvanceDays(11) closes the arrepentimiento window.
        var sub = BillingSandboxFixtures.ActivePaidWithPreapproval(
            trialStart,
            created.PreapprovalId,
            periodStartUtc: harness.UtcNow,
            storeId: storeId ?? draft.StoreId);

        var cancel = new BillingSandboxSelfServiceCancel(harness);
        cancel.Track(sub);
        return (sub, snap, cancel);
    }
}
