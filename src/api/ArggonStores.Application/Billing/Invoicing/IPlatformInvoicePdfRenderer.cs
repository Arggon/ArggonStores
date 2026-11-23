namespace ArggonStores.Application.Billing.Invoicing;


public sealed record PlatformInvoicePdfRequest(
    string IssuerCuit,
    string IssuerLegalName,
    string InvoiceLetter,
    int CbteTipo,
    int PtoVta,
    long CbteNro,
    DateOnly CbteFch,
    decimal AmountArs,
    string Currency,
    string? ReceiverName,
    int? ReceiverDocTipo,
    long? ReceiverDocNro,
    string Cae,
    DateOnly CaeFchVto,
    string QrUrl,
    string QrJson);

public sealed record PlatformInvoicePdfResult(byte[] PdfBytes, string ContentType);





public interface IPlatformInvoicePdfRenderer
{
    Task<PlatformInvoicePdfResult> RenderAsync(
        PlatformInvoicePdfRequest request,
        CancellationToken cancellationToken = default);
}
