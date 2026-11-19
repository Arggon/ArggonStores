using System.Text;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>Deterministic PDF stand-in — embeds CAE + QR URL as UTF-8 text (no real PDF library).</summary>
public sealed class FakePlatformInvoicePdfRenderer : IPlatformInvoicePdfRenderer
{
    public int RenderCalls { get; private set; }
    public PlatformInvoicePdfRequest? LastRequest { get; private set; }
    public bool ThrowOnCancel { get; set; }

    public Task<PlatformInvoicePdfResult> RenderAsync(
        PlatformInvoicePdfRequest request, CancellationToken cancellationToken = default)
    {
        if (ThrowOnCancel && cancellationToken.IsCancellationRequested)
            throw new OperationCanceledException(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Cae);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.QrUrl);
        PlatformFacturaCMoney.EnsureArsAmount(request.AmountArs);

        RenderCalls++;
        LastRequest = request;
        var text =
            $"FACTURA {request.InvoiceLetter}\n" +
            $"CUIT {request.IssuerCuit}\n" +
            $"PtoVta {request.PtoVta} Nro {request.CbteNro}\n" +
            $"Importe {request.AmountArs:0.00} {request.Currency}\n" +
            $"CAE {request.Cae} Vto {request.CaeFchVto:yyyy-MM-dd}\n" +
            $"QR {request.QrUrl}\n";
        return Task.FromResult(new PlatformInvoicePdfResult(
            Encoding.UTF8.GetBytes(text),
            "application/pdf"));
    }
}
