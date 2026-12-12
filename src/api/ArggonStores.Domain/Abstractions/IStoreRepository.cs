using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreRepository : IRepository<Store>
{
    Task<Store?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default);
}
