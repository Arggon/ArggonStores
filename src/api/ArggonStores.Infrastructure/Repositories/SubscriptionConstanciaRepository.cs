using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class SubscriptionConstanciaRepository : ISubscriptionConstanciaRepository
{
    private readonly PosDbContext _db;

    public SubscriptionConstanciaRepository(PosDbContext db) => _db = db;

    public async Task AddAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
    {
        await _db.SubscriptionConstancias.AddAsync(constancia, cancellationToken);
    }

    public Task<SubscriptionConstancia?> FindByCancellationRequestIdAsync(
        Guid cancellationRequestId,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionConstancias.AsNoTracking()
            .FirstOrDefaultAsync(c => c.CancellationRequestId == cancellationRequestId, cancellationToken);

    public Task<SubscriptionConstancia?> FindByTramiteIdAsync(
        string tramiteId,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionConstancias.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TramiteId == tramiteId, cancellationToken);

    public async Task<IReadOnlyList<SubscriptionConstancia>> ListOverduePendingAsync(
        DateTime nowUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (take <= 0)
            return Array.Empty<SubscriptionConstancia>();

        // Platform sweep under RunAsPlatform. Exclude rows that already have an overdue event
        // for the same tramiteId (ProviderReference).
        // Delivery PR (L2): also exclude successfully delivered constancias — see interface docs.
        var overdueReason = StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h;
        var query =
            from c in _db.SubscriptionConstancias.AsNoTracking()
            where c.DeliveryStatus == SubscriptionConstancia.DeliveryStatusPending
                  && c.DueByAt <= nowUtc
                  && !_db.StoreSubscriptionEvents.Any(e =>
                      e.StoreSubscriptionId == c.StoreSubscriptionId
                      && e.Reason == overdueReason
                      && e.ProviderReference == c.TramiteId)
            select c;

        if (afterId is { } after)
            query = query.Where(c => c.Id > after);

        return await query
            .OrderBy(c => c.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }
}
