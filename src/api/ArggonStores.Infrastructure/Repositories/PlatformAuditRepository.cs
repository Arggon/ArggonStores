using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class PlatformAuditRepository : IPlatformAuditRepository
{
    private readonly PosDbContext _context;

    public PlatformAuditRepository(PosDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(PlatformAudit audit, CancellationToken cancellationToken = default)
    {
        await _context.PlatformAudits.AddAsync(audit, cancellationToken);
    }
}
