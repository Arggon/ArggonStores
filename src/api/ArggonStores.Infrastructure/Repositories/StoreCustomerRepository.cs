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
            // DNI/CUIT and phone also match ignoring separators ("20345678" finds "20-345678-...").
            var digits = new string(search.Where(char.IsDigit).ToArray());
            var digitTerm = digits.Length >= 3 ? $"%{digits}%" : null;
            query = query.Where(c =>
                EF.Functions.Like(c.FullName.ToLower(), term) ||
                (c.Email != null && EF.Functions.Like(c.Email, term)) ||
                (c.DocumentNumber != null && EF.Functions.Like(c.DocumentNumber, term)) ||
                (c.Phone != null && EF.Functions.Like(c.Phone, term)) ||
                (digitTerm != null && c.DocumentNumber != null && EF.Functions.Like(c.DocumentNumber.Replace("-", "").Replace(".", ""), digitTerm)) ||
                (digitTerm != null && c.Phone != null && EF.Functions.Like(c.Phone.Replace(" ", "").Replace("-", ""), digitTerm)));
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

    public async Task<Dictionary<Guid, StoreCustomerSaleStats>> GetSaleStatsAsync(Guid storeId, IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken = default)
    {
        if (customerIds.Count == 0)
            return new Dictionary<Guid, StoreCustomerSaleStats>();
        var ids = customerIds.ToList();
        var rows = await _context.Sales.AsNoTracking()
            .Where(s => s.StoreId == storeId && s.Status == SaleStatus.Completed && s.CustomerId != null && ids.Contains(s.CustomerId.Value))
            .GroupBy(s => s.CustomerId!.Value)
            .Select(g => new StoreCustomerSaleStats(g.Key, g.Count(), g.Sum(s => s.Total), g.Max(s => (DateTime?)s.CreatedAt)))
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.CustomerId);
    }

    public async Task<List<StoreCustomerHistoryRow>> GetHistoryAsync(Guid storeId, Guid customerId, string? email, int take, CancellationToken cancellationToken = default)
    {
        var sales = await _context.Sales.AsNoTracking()
            .Where(s => s.StoreId == storeId && s.CustomerId == customerId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(take)
            .Select(s => new StoreCustomerHistoryRow(s.CreatedAt, true, s.ReceiptNumber, s.Total, s.Status == SaleStatus.Voided ? "Anulada" : "Completada"))
            .ToListAsync(cancellationToken);

        var orders = new List<StoreCustomerHistoryRow>();
        if (!string.IsNullOrWhiteSpace(email))
        {
            var mail = email.ToLowerInvariant();
            var raw = await _context.EcommerceOrders.AsNoTracking()
                .Where(o => o.StoreId == storeId && o.PaymentStatus == PaymentStatus.Paid && o.CustomerEmail.ToLower() == mail)
                .OrderByDescending(o => o.CreatedAt)
                .Take(take)
                .Select(o => new { o.CreatedAt, o.Id, o.Total })
                .ToListAsync(cancellationToken);
            orders = raw.Select(o => new StoreCustomerHistoryRow(o.CreatedAt, false, "#" + o.Id.ToString("N")[..8].ToUpperInvariant(), o.Total, "Pagado")).ToList();
        }

        return sales.Concat(orders).OrderByDescending(r => r.CreatedAtUtc).Take(take).ToList();
    }
}
