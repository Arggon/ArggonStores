using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

/// <summary>#974 monotributo tripwire — append-only audit persistence.</summary>
public interface IMonotributoTripwireAuditRepository
{
    Task<bool> ExistsAsync(
        DateOnly evaluationDateArt,
        string track,
        string level,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts the audit row. Returns false when the unique (day, track, level) key already exists
    /// (idempotent re-run of the daily job).
    /// </summary>
    Task<bool> TryAddAsync(MonotributoTripwireAudit audit, CancellationToken cancellationToken = default);
}
