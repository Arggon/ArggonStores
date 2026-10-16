using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreCustomerRepository : Repository<StoreCustomer>, IStoreCustomerRepository
{
    public StoreCustomerRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<List<StoreCustomer>> GetByStoreAsync(Guid storeId, string? search, CancellationToken cancellationToken = default)
    {
        var query = _context.StoreCustomers.AsNoTracking().Where(c => c.StoreId == storeId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim().ToLower()}%";
            query = query.Where(c =>
                EF.Functions.Like(c.FullName.ToLower(), term) ||
                (c.Email != null && EF.Functions.Like(c.Email, term)) ||
                (c.DocumentNumber != null && EF.Functions.Like(c.DocumentNumber, term)) ||
                (c.Phone != null && EF.Functions.Like(c.Phone, term)));
        }
        return await query.OrderBy(c => c.FullName).Take(500).ToListAsync(cancellationToken);
    }

    public Task<StoreCustomer?> GetForStoreAsync(Guid storeId, Guid id, CancellationToken cancellationToken = default)
        => _context.StoreCustomers.FirstOrDefaultAsync(c => c.StoreId == storeId && c.Id == id, cancellationToken);

    public Task<bool> EmailExistsAsync(Guid storeId, string email, Guid? exceptId, CancellationToken cancellationToken = default)
        => _context.StoreCustomers.AnyAsync(c => c.StoreId == storeId && c.Email == email && (exceptId == null || c.Id != exceptId), cancellationToken);

    public async Task<Dictionary<string, StoreCustomerOrderStats>> GetOrderStatsAsync(Guid storeId, IReadOnlyCollection<string> emails, CancellationToken cancellationToken = default)
    {
        if (emails.Count == 0)
            return new Dictionary<string, StoreCustomerOrderStats>();
        var list = emails.ToList();
        var rows = await _context.EcommerceOrders.AsNoTracking()
            .Where(o => o.StoreId == storeId && o.PaymentStatus == PaymentStatus.Paid && list.Contains(o.CustomerEmail.ToLower()))
            .GroupBy(o => o.CustomerEmail.ToLower())
            .Select(g => new StoreCustomerOrderStats(g.Key, g.Count(), g.Sum(o => o.Total), g.Max(o => (DateTime?)o.CreatedAt)))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Email);
    }
}
