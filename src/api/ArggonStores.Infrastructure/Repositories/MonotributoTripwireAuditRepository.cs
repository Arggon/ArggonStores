using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class MonotributoTripwireAuditRepository : IMonotributoTripwireAuditRepository
{
    private readonly PosDbContext _db;

    public MonotributoTripwireAuditRepository(PosDbContext db)
    {
        _db = db;
    }

    public async Task<MonotributoTripwireLatestState?> GetLatestForTrackAsync(
        string track,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.MonotributoTripwireAudits
            .AsNoTracking()
            .Where(a => a.Track == track)
            .OrderByDescending(a => a.EvaluationDateArt)
            .ThenByDescending(a => a.CreatedAtUtc)
            .Select(a => new { a.Level, a.CapLabel, a.CapArs })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null
            ? null
            : new MonotributoTripwireLatestState(row.Level, row.CapLabel, row.CapArs);
    }

    public Task<bool> ExistsAsync(
        DateOnly evaluationDateArt,
        string track,
        string level,
        CancellationToken cancellationToken = default) =>
        _db.MonotributoTripwireAudits
            .AsNoTracking()
            .AnyAsync(
                a => a.EvaluationDateArt == evaluationDateArt
                     && a.Track == track
                     && a.Level == level,
                cancellationToken);

    public async Task<bool> TryAddAsync(MonotributoTripwireAudit audit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(audit);
        _db.MonotributoTripwireAudits.Add(audit);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _db.Entry(audit).State = EntityState.Detached;
            return false;
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
