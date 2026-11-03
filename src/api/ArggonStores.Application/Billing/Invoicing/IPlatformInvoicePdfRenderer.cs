namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Authorized invoice fields needed to place CAE + QR on a PDF (RG 1415 / RG 4892).</summary>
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

/// <summary>
/// Renders PDF + QR placement from stored authorized fields.
/// Manual path prefers ARCA's own PDF; branded re-render must keep every mandatory field.
/// </summary>
public interface IPlatformInvoicePdfRenderer
{
    Task<PlatformInvoicePdfResult> RenderAsync(
        PlatformInvoicePdfRequest request,
        CancellationToken cancellationToken = default);
}
