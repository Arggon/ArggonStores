using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class CashTransactionRepository : Repository<CashTransaction>, ICashTransactionRepository
{
    public CashTransactionRepository(PosDbContext context) : base(context) { }

    public async Task<List<CashTransaction>> GetByShiftAsync(Guid cashShiftId, CancellationToken cancellationToken = default)
    {
        return await _context.CashTransactions
            .Where(ct => ct.CashShiftId == cashShiftId)
            .OrderBy(ct => ct.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<CashTransaction>> GetByShiftAndTypeAsync(Guid cashShiftId, CashTransactionType type, CancellationToken cancellationToken = default)
    {
        return await _context.CashTransactions
            .Where(ct => ct.CashShiftId == cashShiftId && ct.Type == type)
            .OrderBy(ct => ct.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<CashTransaction>> GetByReferenceAsync(string referenceType, Guid referenceId, CancellationToken cancellationToken = default)
    {
        return await _context.CashTransactions
            .Where(ct => ct.ReferenceType == referenceType && ct.ReferenceId == referenceId)
            .ToListAsync(cancellationToken);
    }
}
