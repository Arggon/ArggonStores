using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class WithdrawalRequestRepository : Repository<OrderWithdrawalRequest>, IWithdrawalRequestRepository
{
    public WithdrawalRequestRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<OrderWithdrawalRequest?> GetByIdForStoreAsync(
        Guid storeId, Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .FirstOrDefaultAsync(w => w.Id == id && w.StoreId == storeId, cancellationToken);
    }

    public async Task<OrderWithdrawalRequest?> GetOpenByOrderAsync(
        Guid storeId, Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .Where(w => w.StoreId == storeId && w.OrderId == orderId)
            .Where(w => w.Status == WithdrawalRequestStatus.Requested
                || w.Status == WithdrawalRequestStatus.MerchantNotified
                || w.Status == WithdrawalRequestStatus.Accepted
                || w.Status == WithdrawalRequestStatus.ReturnPending
                || w.Status == WithdrawalRequestStatus.ReturnReceived)
            .OrderByDescending(w => w.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<OrderWithdrawalRequest?> GetLatestByOrderAsync(
        Guid storeId, Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .Where(w => w.StoreId == storeId && w.OrderId == orderId)
            .OrderByDescending(w => w.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> ClaimCodeExistsAsync(
        Guid storeId, string claimCode, CancellationToken cancellationToken = default)
    {
        var normalized = claimCode.Trim().ToUpperInvariant();
        return await _context.OrderWithdrawalRequests
            .AnyAsync(w => w.StoreId == storeId && w.ClaimCode == normalized, cancellationToken);
    }

    public async Task<List<OrderWithdrawalRequest>> ListForStoreAsync(
        Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .AsNoTracking()
            .Where(w => w.StoreId == storeId)
            .OrderByDescending(w => w.RequestedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<OrderWithdrawalRequest>> GetByCustomerForExportAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .AsNoTracking()
            .Where(w => _context.EcommerceOrders.Any(o => o.Id == w.OrderId && o.CustomerId == customerId))
            .OrderByDescending(w => w.RequestedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<OrderWithdrawalRequest>> GetByCustomerForAnonymizationAsync(
        Guid customerId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .Where(w => _context.EcommerceOrders.Any(o => o.Id == w.OrderId && o.CustomerId == customerId))
            .OrderByDescending(w => w.RequestedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<OrderWithdrawalRequest>> GetByOrderForExportAsync(
        Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .AsNoTracking()
            .Where(w => w.OrderId == orderId)
            .OrderByDescending(w => w.RequestedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<OrderWithdrawalRequest>> GetByOrderForAnonymizationAsync(
        Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.OrderWithdrawalRequests
            .Where(w => w.OrderId == orderId)
            .OrderByDescending(w => w.RequestedAt)
            .ToListAsync(cancellationToken);
    }
}
