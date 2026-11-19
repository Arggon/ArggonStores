using System.Collections.Concurrent;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Infrastructure.Billing.Invoicing;

/// <summary>
/// Process-local PDF blob stand-in for #974 PDF/QR persistence. Not durable across
/// restarts and never talks to Azure — swap for a real blob adapter later.
/// </summary>
public sealed class InMemoryPlatformInvoicePdfBlobStore : IPlatformInvoicePdfBlobStore
{
    private readonly ConcurrentDictionary<Guid, (byte[] Bytes, string ContentType)> _blobs = new();

    public int PersistedBlobCount => _blobs.Count;

    public bool TryGet(Guid invoiceId, out byte[] bytes, out string contentType)
    {
        if (_blobs.TryGetValue(invoiceId, out var row))
        {
            bytes = row.Bytes;
            contentType = row.ContentType;
            return true;
        }

        bytes = [];
        contentType = string.Empty;
        return false;
    }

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
        // Opaque key — DEFINER stores it on PdfBlobUri (max 1024).
        return Task.FromResult($"memory://platform-invoices/{invoiceId:D}.pdf");
    }
}
