using System.Collections.Concurrent;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>In-test PDF blob store — returns a deterministic fake:// URI (no Azure).</summary>
public sealed class FakePlatformInvoicePdfBlobStore : IPlatformInvoicePdfBlobStore
{
    private readonly ConcurrentDictionary<Guid, byte[]> _blobs = new();

    public int PersistedBlobCount { get; private set; }
    public Guid? LastInvoiceId { get; private set; }
    public byte[]? LastBytes { get; private set; }

    public Task<string> StoreAsync(
        Guid invoiceId,
        byte[] pdfBytes,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        PersistedBlobCount++;
        LastInvoiceId = invoiceId;
        LastBytes = pdfBytes;
        _blobs[invoiceId] = pdfBytes;
        return Task.FromResult($"fake://platform-invoices/{invoiceId:D}.pdf");
    }

    public bool TryGet(Guid invoiceId, out byte[] bytes) => _blobs.TryGetValue(invoiceId, out bytes!);
}
