using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class DataTransferConsentRepository : IDataTransferConsentRepository
{
    private readonly PosDbContext _context;

    public DataTransferConsentRepository(PosDbContext context)
    {
        _context = context;
    }

    public void Add(DataTransferConsent consent) => _context.DataTransferConsents.Add(consent);

    public Task<List<DataTransferConsent>> ListByCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        _context.DataTransferConsents.AsNoTracking()
            .Where(c => c.CustomerId == customerId)
            .OrderBy(c => c.ConsentedAtUtc)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

    public Task<int> RemoveForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        _context.DataTransferConsents
            .Where(c => c.CustomerId == customerId)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<List<DataTransferConsent>> ListByOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default) =>
        _context.DataTransferConsents.AsNoTracking()
            .Where(c => c.OrderId == orderId)
            .OrderBy(c => c.ConsentedAtUtc)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

    public Task<int> RemoveForOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        _context.DataTransferConsents
            .Where(c => c.OrderId == orderId)
            .ExecuteDeleteAsync(cancellationToken);
}
