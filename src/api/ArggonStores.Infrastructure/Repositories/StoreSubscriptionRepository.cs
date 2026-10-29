using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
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
}
