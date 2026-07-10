using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Data;

namespace ArggonStores.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly PosDbContext _context;

    public UnitOfWork(PosDbContext context)
    {
        _context = context;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }
}
