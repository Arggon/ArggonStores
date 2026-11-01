using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

/// <summary>#1093 S4 — insert-only PlatformAudit persistence (no update/delete API).</summary>
public interface IPlatformAuditRepository
{
    Task AddAsync(PlatformAudit audit, CancellationToken cancellationToken = default);
}
