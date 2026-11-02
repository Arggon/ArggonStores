using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class MerchantAgreementDocumentRepository : IMerchantAgreementDocumentRepository
{
    private readonly PosDbContext _context;

    public MerchantAgreementDocumentRepository(PosDbContext context)
    {
        _context = context;
    }

    public Task<MerchantAgreementDocument?> GetAsync(
        MerchantAgreementDocumentType documentType,
        string version,
        string locale,
        CancellationToken cancellationToken = default)
    {
        var loc = MerchantAgreementDocument.NormalizeLocale(locale);
        return _context.MerchantAgreementDocuments.AsNoTracking()
            .FirstOrDefaultAsync(
                d => d.DocumentType == documentType
                    && d.Version == version
                    && d.Locale == loc,
                cancellationToken);
    }
}
