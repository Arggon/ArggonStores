using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

/// <summary>#974 monotributo tripwire — append-only audit persistence.</summary>
public interface IMonotributoTripwireAuditRepository
{
    /// <summary>
    /// Latest recorded alert level for <paramref name="track"/> (any ART day), or null if none.
    /// Used for alert-on-crossing (Finance: notify only when the level changes).
    /// </summary>
    Task<string?> GetLatestLevelForTrackAsync(
        string track,
        CancellationToken cancellationToken = default);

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
