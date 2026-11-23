using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreSettingsRepository : IRepository<StoreSettings>
{
    Task<StoreSettings?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);






    Task<Guid?> FindStoreIdByMercadoPagoUserAsync(string? userIdentifier, CancellationToken cancellationToken = default);
}
