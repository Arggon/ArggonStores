using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class SubscriptionConstanciaDeliveryRepository : ISubscriptionConstanciaDeliveryRepository
{
    private readonly PosDbContext _db;

    public SubscriptionConstanciaDeliveryRepository(PosDbContext db) => _db = db;

    public async Task AddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default) =>
        await _db.SubscriptionConstanciaDeliveries.AddAsync(delivery, cancellationToken);

    public Task<SubscriptionConstanciaDelivery?> FindLatestAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionConstanciaDeliveries
            .AsNoTracking()
            .Where(d => d.ConstanciaId == constanciaId && d.StoreId == storeId)
            .OrderByDescending(d => d.OccurredAt)
            .ThenByDescending(d => d.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> HasDeliveredAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionConstanciaDeliveries.AnyAsync(
            d => d.ConstanciaId == constanciaId
                 && d.StoreId == storeId
                 && d.Outcome == SubscriptionConstanciaDelivery.OutcomeDelivered,
            cancellationToken);
}
