using ArggonStores.Shared;

namespace ArggonStores.Application.Abstractions;

public interface IReceiptService
{
    Task<byte[]> GenerateReceiptPdfAsync(Guid saleId, Guid storeId);
    Task InvalidateCacheAsync(Guid saleId);
    Task<byte[]> GenerateReceiptPreviewPdfAsync(Guid storeId, CreateSaleRequest request, string cashierName);
}
