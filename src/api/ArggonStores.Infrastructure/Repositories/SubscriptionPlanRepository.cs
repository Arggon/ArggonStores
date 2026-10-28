using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class SubscriptionPlanRepository : ISubscriptionPlanRepository
{
    private readonly PosDbContext _db;

    public SubscriptionPlanRepository(PosDbContext db) => _db = db;

    public Task<SubscriptionPlan?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code, cancellationToken);

    public Task<SubscriptionPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SubscriptionPlan>> GetPublishedAsync(CancellationToken cancellationToken = default) =>
        await _db.SubscriptionPlans.AsNoTracking()
            .Where(p => p.IsPublished)
            .OrderBy(p => p.VolumeMinArs)
            .ToListAsync(cancellationToken);
}
