using ArggonStores.Shared;

namespace ArggonStores.Application.Stores;

public interface IReceiptService
{
    Task<byte[]> GenerateReceiptPdfAsync(Guid saleId, Guid storeId, CancellationToken cancellationToken = default);
    void InvalidateCache(Guid saleId);
    Task<byte[]> GenerateReceiptPreviewPdfAsync(Guid storeId, CreateSaleRequest request, string cashierName, CancellationToken cancellationToken = default);
}
