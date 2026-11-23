using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;


public interface IPlatformAuditRepository
{
    Task AddAsync(PlatformAudit audit, CancellationToken cancellationToken = default);
}
