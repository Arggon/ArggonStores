using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class SubscriptionCancellationRequestRepository : ISubscriptionCancellationRequestRepository
{
    private readonly PosDbContext _db;

    public SubscriptionCancellationRequestRepository(PosDbContext db) => _db = db;

    public async Task AddAsync(SubscriptionCancellationRequest request, CancellationToken cancellationToken = default)
    {
        await _db.SubscriptionCancellationRequests.AddAsync(request, cancellationToken);
    }

    public Task<SubscriptionCancellationRequest?> FindLatestByStoreAndKindAsync(
        Guid storeId,
        string kind,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionCancellationRequests
            .AsNoTracking()
            .Where(r => r.StoreId == storeId && r.Kind == kind)
            .OrderByDescending(r => r.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
}
