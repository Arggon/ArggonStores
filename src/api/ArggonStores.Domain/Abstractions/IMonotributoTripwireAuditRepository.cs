using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;


public readonly record struct MonotributoTripwireLatestState(
    string Level,
    string CapLabel,
    decimal CapArs);


public interface IMonotributoTripwireAuditRepository
{






    Task<MonotributoTripwireLatestState?> GetLatestForTrackAsync(
        string track,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(
        DateOnly evaluationDateArt,
        string track,
        string level,
        CancellationToken cancellationToken = default);





    Task<bool> TryAddAsync(MonotributoTripwireAudit audit, CancellationToken cancellationToken = default);
}
