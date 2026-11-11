using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class SubscriptionConstanciaDeliveryRepository : ISubscriptionConstanciaDeliveryRepository
{
    private readonly PosDbContext _db;

    public SubscriptionConstanciaDeliveryRepository(PosDbContext db) => _db = db;

    public async Task AddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default) =>
        await _db.SubscriptionConstanciaDeliveries.AddAsync(delivery, cancellationToken);

    public async Task<bool> TryAddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default)
    {
        try
        {
            await _db.SubscriptionConstanciaDeliveries.AddAsync(delivery, cancellationToken).ConfigureAwait(false);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.Entry(delivery).State = EntityState.Detached;
            return false;
        }
    }

    public Task<SubscriptionConstanciaDelivery?> FindLatestAsync(
        Guid constanciaId,
        Guid storeId,
        string messageType,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionConstanciaDeliveries
            .Where(d => d.ConstanciaId == constanciaId && d.StoreId == storeId && d.MessageType == messageType)
            .OrderByDescending(d => d.OccurredAt)
            .ThenByDescending(d => d.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> HasDeliveredAsync(
        Guid constanciaId,
        Guid storeId,
        string messageType,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionConstanciaDeliveries.AnyAsync(
            d => d.ConstanciaId == constanciaId
                && d.StoreId == storeId
                && d.MessageType == messageType
                && d.Outcome == SubscriptionConstanciaDelivery.OutcomeDelivered,
            cancellationToken);

    public async Task<string> GetDerivedDeliveryStatusAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default,
        string messageType = SubscriptionConstanciaDelivery.MessageTypeConstancia)
    {
        var latest = await FindLatestAsync(constanciaId, storeId, messageType, cancellationToken).ConfigureAwait(false);
        return latest?.Outcome ?? SubscriptionConstancia.DeliveryStatusPending;
    }
}
