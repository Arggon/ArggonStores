using ArggonStores.Shared;

namespace ArggonStores.Application.Stores;

public interface IReceiptService
{
    Task<byte[]> GenerateReceiptPdfAsync(Guid saleId, Guid storeId, CancellationToken cancellationToken = default);
    Task InvalidateCacheAsync(Guid saleId, CancellationToken cancellationToken = default);
    Task<byte[]> GenerateReceiptPreviewPdfAsync(Guid storeId, CreateSaleRequest request, string cashierName, CancellationToken cancellationToken = default);
}
