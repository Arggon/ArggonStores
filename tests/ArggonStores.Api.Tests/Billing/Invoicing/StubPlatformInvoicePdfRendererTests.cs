using System.Text;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Infrastructure.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Invoicing;

public class StubPlatformInvoicePdfRendererTests
{
    [Fact]
    public async Task RenderAsync_BytesStartWithPdf14_AndKeepQrUrl()
    {
        var renderer = new StubPlatformInvoicePdfRenderer();
        // Long QR forces MaxPayloadChars truncation; QR is first so the link survives.
        var qr = "https://www.arca.gob.ar/fe/qr/?p=" + new string('A', 180);
        var result = await renderer.RenderAsync(new PlatformInvoicePdfRequest(
            IssuerCuit: "20111111112",
            IssuerLegalName: "Stub Issuer",
            InvoiceLetter: "C",
            CbteTipo: 11,
            PtoVta: 2,
            CbteNro: 1,
            CbteFch: new DateOnly(2026, 11, 9),
            AmountArs: 1234.56m,
            Currency: "ARS",
            ReceiverName: "Buyer",
            ReceiverDocTipo: 80,
            ReceiverDocNro: 20111111112,
            Cae: "12345678901234",
            CaeFchVto: new DateOnly(2026, 11, 16),
            QrUrl: qr,
            QrJson: "{}"));

        Assert.Equal("application/pdf", result.ContentType);
        var head = Encoding.ASCII.GetString(result.PdfBytes, 0, Math.Min(8, result.PdfBytes.Length));
        Assert.StartsWith("%PDF-1.4", head, StringComparison.Ordinal);
        var body = Encoding.ASCII.GetString(result.PdfBytes);
        Assert.Contains("QR https://www.arca.gob.ar/fe/qr/", body, StringComparison.Ordinal);
        // Truncation may drop trailing CAE fields; QR-first is the stub contract.
        Assert.True(body.Length > 0);
    }

    [Fact]
    public async Task RenderAsync_ShortPayload_IncludesCaeBeforeEscape()
    {
        var renderer = new StubPlatformInvoicePdfRenderer();
        var result = await renderer.RenderAsync(new PlatformInvoicePdfRequest(
            IssuerCuit: "20111111112",
            IssuerLegalName: "Stub Issuer",
            InvoiceLetter: "C",
            CbteTipo: 11,
            PtoVta: 2,
            CbteNro: 1,
            CbteFch: new DateOnly(2026, 11, 9),
            AmountArs: 100.00m,
            Currency: "ARS",
            ReceiverName: "Buyer",
            ReceiverDocTipo: 80,
            ReceiverDocNro: 20111111112,
            Cae: "12345678901234",
            CaeFchVto: new DateOnly(2026, 11, 16),
            QrUrl: "https://www.arca.gob.ar/fe/qr/?p=short",
            QrJson: "{}"));

        var body = Encoding.ASCII.GetString(result.PdfBytes);
        Assert.StartsWith("%PDF-1.4", body, StringComparison.Ordinal);
        Assert.Contains("QR https://www.arca.gob.ar/fe/qr/?p=short", body, StringComparison.Ordinal);
        Assert.Contains("CAE 12345678901234", body, StringComparison.Ordinal);
    }
}
