using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class StoreSubscriptionRepository : IStoreSubscriptionRepository
{
    private readonly PosDbContext _db;

    public StoreSubscriptionRepository(PosDbContext db) => _db = db;

    public async Task AddAsync(StoreSubscription subscription, CancellationToken cancellationToken = default) =>
        await _db.StoreSubscriptions.AddAsync(subscription, cancellationToken);

    public async Task AddEventAsync(StoreSubscriptionEvent subscriptionEvent, CancellationToken cancellationToken = default) =>
        await _db.StoreSubscriptionEvents.AddAsync(subscriptionEvent, cancellationToken);

    public Task<StoreSubscription?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        _db.StoreSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken);

    public Task<StoreSubscription?> GetTrackedByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        _db.StoreSubscriptions.FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken);

    public Task<StoreSubscription?> GetTrackedByStoreIdForUpdateAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        // xmin is a PostgreSQL system column — not included in SELECT * — but the entity maps
        // it as IsRowVersion, so FromSql must project it explicitly or EF fails with 42703.
        _db.StoreSubscriptions
            .FromSql($"""SELECT *, xmin FROM "StoreSubscriptions" WHERE "StoreId" = {storeId} FOR UPDATE""")
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListStoreIdsForLifecycleSweepAsync(
        DateTime nowUtc,
        int reminderHorizonDays,
        Guid? afterStoreId,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (take <= 0)
            return Array.Empty<Guid>();

        var reminderHorizon = nowUtc.AddDays(reminderHorizonDays);
        // Call under RunAsPlatform: IsPlatform bypasses the ADR-0008 tenant filter
        // (no IgnoreQueryFilters — prefer TenantFilterBypass / #1038).
        // Keyset page: deterministic OrderBy(StoreId), StoreId > afterStoreId, Take(N).
        // Partial index IX_StoreSubscriptions_LifecycleSweep supports Status/TrialEndsAt.
        var query = _db.StoreSubscriptions
            .AsNoTracking()
            .Where(s =>
                (s.Status == SubscriptionStatus.Trial && s.TrialEndsAt <= reminderHorizon)
                || s.Status == SubscriptionStatus.AwaitingPaymentMethod
                || s.Status == SubscriptionStatus.PastDue
                || s.Status == SubscriptionStatus.ReadOnly
                || s.Status == SubscriptionStatus.Suspended);

        if (afterStoreId is { } after)
            query = query.Where(s => s.StoreId > after);

        return await query
            .OrderBy(s => s.StoreId)
            .Take(take)
            .Select(s => s.StoreId)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        CancellationToken cancellationToken = default) =>
        HasEventWithReasonAsync(storeSubscriptionId, reason, providerReference: null, cancellationToken);

    public Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        string? providerReference,
        CancellationToken cancellationToken = default)
    {
        var query = _db.StoreSubscriptionEvents.AsNoTracking()
            .Where(e => e.StoreSubscriptionId == storeSubscriptionId && e.Reason == reason);
        if (providerReference is not null)
            query = query.Where(e => e.ProviderReference == providerReference);
        return query.AnyAsync(cancellationToken);
    }

    public async Task<Guid?> FindStoreIdByMpPreapprovalIdAsync(
        string mpPreapprovalId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mpPreapprovalId))
            return null;
        var id = mpPreapprovalId.Trim();
        return await _db.StoreSubscriptions.AsNoTracking()
            .Where(s => s.MpPreapprovalId == id)
            .Select(s => (Guid?)s.StoreId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListStoreIdsForBandSweepAsync(
        Guid? afterStoreId,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (take <= 0)
            return Array.Empty<Guid>();

        // Call under RunAsPlatform: IsPlatform bypasses the ADR-0008 tenant filter
        // (same pattern as ListStoreIdsForLifecycleSweepAsync / #1038).
        var query = _db.StoreSubscriptions
            .AsNoTracking()
            .Where(s =>
                s.Status == SubscriptionStatus.Trial
                || s.Status == SubscriptionStatus.Active
                || s.Status == SubscriptionStatus.AwaitingPaymentMethod
                || s.Status == SubscriptionStatus.PastDue
                || s.Status == SubscriptionStatus.ReadOnly
                || s.Status == SubscriptionStatus.Suspended);

        if (afterStoreId is { } after)
            query = query.Where(s => s.StoreId > after);

        return await query
            .OrderBy(s => s.StoreId)
            .Take(take)
            .Select(s => s.StoreId)
            .ToListAsync(cancellationToken);
    }
}
