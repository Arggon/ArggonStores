using ArggonStores.Shared.Export;

namespace ArggonStores.Application.Export;





public interface IMerchantDataExportRepository
{
    Task<MerchantDataExportDocument?> BuildAsync(Guid storeId, DateTime exportedAtUtc, CancellationToken cancellationToken = default);
}
