using System.Collections.Concurrent;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Infrastructure.Billing.Invoicing;





public sealed class InMemoryPlatformInvoicePdfBlobStore : IPlatformInvoicePdfBlobStore
{
    private readonly ConcurrentDictionary<Guid, (byte[] Bytes, string ContentType)> _blobs = new();

    public int PersistedBlobCount => _blobs.Count;

    public Task<string> StoreAsync(
        Guid invoiceId,
        byte[] pdfBytes,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes are required.", nameof(pdfBytes));
        if (string.IsNullOrWhiteSpace(contentType))
            throw new ArgumentException("Content type is required.", nameof(contentType));

        _blobs[invoiceId] = (pdfBytes, contentType.Trim());

        return Task.FromResult($"memory://platform-invoices/{invoiceId:D}.pdf");
    }
}
