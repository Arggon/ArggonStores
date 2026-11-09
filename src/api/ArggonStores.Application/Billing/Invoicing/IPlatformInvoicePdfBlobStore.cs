namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Persists the authorized Factura C PDF blob and returns an opaque storage key / URI
/// written to <c>PlatformSubscriptionInvoices.PdfBlobUri</c>. Fake / in-memory is OK
/// until the real blob pipeline lands (task-974-pdf-qr-persistence). No Azure/prod storage.
/// </summary>
public interface IPlatformInvoicePdfBlobStore
{
    /// <summary>Stores <paramref name="pdfBytes"/> and returns a durable key (max 1024 chars).</summary>
    Task<string> StoreAsync(
        Guid invoiceId,
        byte[] pdfBytes,
        string contentType,
        CancellationToken cancellationToken = default);
}
