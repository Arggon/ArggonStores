using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

/// <summary>Latest recorded state for a track (any ART day), or null if none.</summary>
public readonly record struct MonotributoTripwireLatestState(
    string Level,
    string CapLabel,
    decimal CapArs);

/// <summary>#974 monotributo tripwire — append-only audit persistence.</summary>
public interface IMonotributoTripwireAuditRepository
{
    /// <summary>
    /// Latest recorded state for <paramref name="track"/> (any ART day), or null if none.
    /// Ordered by <c>(EvaluationDateArt, CreatedAtUtc)</c> descending. Used for
    /// alert-on-crossing: notify when level, cap, or label changes, including a drop
    /// back to <c>none</c>.
    /// </summary>
    Task<MonotributoTripwireLatestState?> GetLatestForTrackAsync(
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
