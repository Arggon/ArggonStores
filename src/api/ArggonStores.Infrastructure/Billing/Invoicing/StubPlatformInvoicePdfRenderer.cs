using System.Text;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Infrastructure.Billing.Invoicing;

/// <summary>
/// Deterministic PDF stand-in for #974 — embeds CAE + QR URL as UTF-8 text.
/// No real PDF library and no network. Replace when the production renderer lands.
/// </summary>
public sealed class StubPlatformInvoicePdfRenderer : IPlatformInvoicePdfRenderer
{
    public Task<PlatformInvoicePdfResult> RenderAsync(
        PlatformInvoicePdfRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Cae);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.QrUrl);
        PlatformFacturaCMoney.EnsureArsAmount(request.AmountArs);

        var text =
            $"FACTURA {request.InvoiceLetter}\n" +
            $"CUIT {request.IssuerCuit}\n" +
            $"PtoVta {request.PtoVta} Nro {request.CbteNro}\n" +
            $"Importe {request.AmountArs:0.00} {request.Currency}\n" +
            $"CAE {request.Cae} Vto {request.CaeFchVto:yyyy-MM-dd}\n" +
            $"QR {request.QrUrl}\n" +
            $"Receptor DocTipo {request.ReceiverDocTipo} DocNro {request.ReceiverDocNro}\n";
        return Task.FromResult(new PlatformInvoicePdfResult(
            Encoding.UTF8.GetBytes(text),
            "application/pdf"));
    }
}
