using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class MerchantAgreementAcceptanceRepository : IMerchantAgreementAcceptanceRepository
{
    private readonly PosDbContext _context;

    public MerchantAgreementAcceptanceRepository(PosDbContext context)
    {
        _context = context;
    }

    public void Add(MerchantAgreementAcceptance acceptance) =>
        _context.MerchantAgreementAcceptances.Add(acceptance);

    public async Task<IReadOnlyDictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>> GetLatestByStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        // Tenant-scoped: one store's rows are small; pick latest per DocumentType in memory
        // so EF does not need a window-function translation.
        var rows = await _context.MerchantAgreementAcceptances.AsNoTracking()
            .Where(a => a.StoreId == storeId)
            .OrderByDescending(a => a.AcceptedAtUtc)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(a => a.DocumentType)
            .ToDictionary(g => g.Key, g => g.First());
    }

    public Task<List<MerchantAgreementAcceptance>> ListByStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default) =>
        _context.MerchantAgreementAcceptances.AsNoTracking()
            .Where(a => a.StoreId == storeId)
            .OrderByDescending(a => a.AcceptedAtUtc)
            .ToListAsync(cancellationToken);
}
