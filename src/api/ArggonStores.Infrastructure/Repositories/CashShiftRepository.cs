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

    // Date bounds follow the sales-history convention (SaleRepository.GetSalesPaginatedAsync):
    // the client sends date-picker values as Unspecified-Kind DateTimes, so normalize
    // them to UTC instants (Npgsql rejects Unspecified against the timestamptz
    // OpenedAt column) and treat `to` as an inclusive day bound — every shift opened
    // on that UTC day matches.
    public async Task<List<CashShift>> GetShiftsByStoreAsync(Guid storeId, int page, int pageSize, Guid? cashierId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default)
    {
        var utcFrom = from.HasValue ? EnsureUtc(from.Value) : (DateTime?)null;
        var utcToExclusive = to.HasValue ? EnsureUtc(to.Value).Date.AddDays(1) : (DateTime?)null;

        return await _context.CashShifts
            .Include(cs => cs.Cashier)
            .Where(cs => cs.StoreId == storeId
                && (!cashierId.HasValue || cs.CashierId == cashierId.Value)
                && (!utcFrom.HasValue || cs.OpenedAt >= utcFrom.Value)
                && (!utcToExclusive.HasValue || cs.OpenedAt < utcToExclusive.Value))
            .OrderByDescending(cs => cs.OpenedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetShiftCountByStoreAsync(Guid storeId, Guid? cashierId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default)
    {
        var utcFrom = from.HasValue ? EnsureUtc(from.Value) : (DateTime?)null;
        var utcToExclusive = to.HasValue ? EnsureUtc(to.Value).Date.AddDays(1) : (DateTime?)null;

        return await _context.CashShifts
            .CountAsync(cs => cs.StoreId == storeId
                && (!cashierId.HasValue || cs.CashierId == cashierId.Value)
                && (!utcFrom.HasValue || cs.OpenedAt >= utcFrom.Value)
                && (!utcToExclusive.HasValue || cs.OpenedAt < utcToExclusive.Value), cancellationToken);
    }

    // Unspecified (date-picker / ":O" without designator) is read as UTC; Local is
    // converted; Utc passes through. Mirrors SaleRepository.EnsureUtc.
    private static DateTime EnsureUtc(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
            return value;
        if (value.Kind == DateTimeKind.Local)
            return value.ToUniversalTime();
        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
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
