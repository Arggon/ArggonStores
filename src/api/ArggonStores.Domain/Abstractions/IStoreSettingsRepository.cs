using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreSettingsRepository : IRepository<StoreSettings>
{
    Task<StoreSettings?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the store whose MercadoPago account (<see cref="StoreSettings.MercadoPagoUserId"/>
    /// or <see cref="StoreSettings.MercadoPagoCollectorId"/>) matches <paramref name="userIdentifier"/>.
    /// Returns <see langword="null"/> when no store matches.
    /// </summary>
    Task<Guid?> FindStoreIdByMercadoPagoUserAsync(string? userIdentifier, CancellationToken cancellationToken = default);
}
