namespace ArggonStores.Application.Billing.Invoicing;






public interface IPlatformInvoicePdfBlobStore
{



    Task<string> StoreAsync(
        Guid invoiceId,
        byte[] pdfBytes,
        string contentType,
        CancellationToken cancellationToken = default);
}
