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

    public async Task<IReadOnlyList<Guid>> ListStoreIdsForLifecycleSweepAsync(
        DateTime nowUtc,
        int reminderHorizonDays,
        CancellationToken cancellationToken = default)
    {
        var reminderHorizon = nowUtc.AddDays(reminderHorizonDays);
        // Call under RunAsPlatform: IsPlatform bypasses the ADR-0008 tenant filter
        // (no IgnoreQueryFilters — prefer TenantFilterBypass / #1038).
        return await _db.StoreSubscriptions
            .AsNoTracking()
            .Where(s =>
                (s.Status == SubscriptionStatus.Trial && s.TrialEndsAt <= reminderHorizon)
                || s.Status == SubscriptionStatus.AwaitingPaymentMethod
                || s.Status == SubscriptionStatus.PastDue
                || s.Status == SubscriptionStatus.ReadOnly
                || s.Status == SubscriptionStatus.Suspended)
            .Select(s => s.StoreId)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        CancellationToken cancellationToken = default) =>
        _db.StoreSubscriptionEvents.AsNoTracking()
            .AnyAsync(
                e => e.StoreSubscriptionId == storeSubscriptionId && e.Reason == reason,
                cancellationToken);
}
