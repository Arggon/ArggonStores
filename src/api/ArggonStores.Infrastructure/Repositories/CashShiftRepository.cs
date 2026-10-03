using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class CashShiftRepository : Repository<CashShift>, ICashShiftRepository
{
    public CashShiftRepository(PosDbContext context) : base(context) { }

    public async Task<CashShift?> GetOpenShiftByCashierAsync(Guid cashierId, CancellationToken cancellationToken = default)
    {
        return await _context.CashShifts
            .Include(cs => cs.Transactions)
            .FirstOrDefaultAsync(cs => cs.CashierId == cashierId && cs.Status == CashShiftStatus.Open, cancellationToken);
    }

    // Bounds arrive as final UTC instants: the caller (CashShiftService) owns
    // the day semantics — the same convention as the sales-history date filter
    // (spec sales-history-date-range-143 / cash-management-026): store-local
    // calendar days when the store has a configured timezone, UTC calendar
    // days otherwise. `toUtcExclusive` is pre-expanded to the exclusive start
    // of the following day, so every shift opened on the filtered day matches.
    public async Task<List<CashShift>> GetShiftsByStoreAsync(Guid storeId, int page, int pageSize, Guid? cashierId = null, DateTime? fromUtc = null, DateTime? toUtcExclusive = null, CancellationToken cancellationToken = default)
    {
        return await _context.CashShifts
            .Include(cs => cs.Cashier)
            .Where(cs => cs.StoreId == storeId
                && (!cashierId.HasValue || cs.CashierId == cashierId.Value)
                && (!fromUtc.HasValue || cs.OpenedAt >= fromUtc.Value)
                && (!toUtcExclusive.HasValue || cs.OpenedAt < toUtcExclusive.Value))
            .OrderByDescending(cs => cs.OpenedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetShiftCountByStoreAsync(Guid storeId, Guid? cashierId = null, DateTime? fromUtc = null, DateTime? toUtcExclusive = null, CancellationToken cancellationToken = default)
    {
        return await _context.CashShifts
            .CountAsync(cs => cs.StoreId == storeId
                && (!cashierId.HasValue || cs.CashierId == cashierId.Value)
                && (!fromUtc.HasValue || cs.OpenedAt >= fromUtc.Value)
                && (!toUtcExclusive.HasValue || cs.OpenedAt < toUtcExclusive.Value), cancellationToken);
    }

    public async Task<List<CashShift>> GetPendingReconciliationByStoreAsync(Guid storeId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        return await _context.CashShifts
            .Include(cs => cs.Cashier)
            .Where(cs => cs.StoreId == storeId
                && cs.Status == CashShiftStatus.Closed
                && cs.ReconciliationStatus == CashReconciliationStatus.Pending)
            .OrderByDescending(cs => cs.OpenedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetPendingReconciliationCountByStoreAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.CashShifts
            .CountAsync(cs => cs.StoreId == storeId
                && cs.Status == CashShiftStatus.Closed
                && cs.ReconciliationStatus == CashReconciliationStatus.Pending, cancellationToken);
    }

    public async Task<CashShift?> GetBySaleReferenceAsync(Guid saleId, CancellationToken cancellationToken = default)
    {
        return await _context.CashTransactions
            .Include(ct => ct.CashShift)
            .Where(ct => ct.ReferenceType == "Sale" && ct.ReferenceId == saleId)
            .Select(ct => ct.CashShift)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<CashShift?> GetByIdWithCashierAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.CashShifts
            .Include(cs => cs.Cashier)
            .FirstOrDefaultAsync(cs => cs.Id == id, cancellationToken);
    }
}
