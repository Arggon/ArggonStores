using System.Text;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Infrastructure.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Invoicing;

public class StubPlatformInvoicePdfRendererTests
{
    [Fact]
    public async Task RenderAsync_RealLengthQrUrl_KeepsCaeAndQr()
    {
        var renderer = new StubPlatformInvoicePdfRenderer();
        // Real RG 4892 URL length (~350-450 chars): base host + base64 of the v1 JSON payload.
        var built = PlatformArcaQrPayloadBuilder.Build(new PlatformArcaQrPayload(
            Fecha: new DateOnly(2026, 11, 9),
            IssuerCuit: "20111111112",
            PtoVta: 2,
            TipoCmp: 11,
            NroCmp: 1,
            Importe: 1234.56m,
            Moneda: "PES",
            Ctz: 1m,
            TipoDocRec: 80,
            NroDocRec: 20111111112,
            TipoCodAut: PlatformArcaQrPayloadBuilder.TipoCodAutCae,
            CodAut: "12345678901234"));
        Assert.True(built.QrUrl.Length >= 300, $"expected a real-length QR URL, got {built.QrUrl.Length}");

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
            QrUrl: built.QrUrl,
            QrJson: built.QrJson));

        Assert.Equal("application/pdf", result.ContentType);
        var body = Encoding.ASCII.GetString(result.PdfBytes);
        Assert.StartsWith("%PDF-1.4", body, StringComparison.Ordinal);
        Assert.Contains("CAE 12345678901234", body, StringComparison.Ordinal);
        Assert.Contains("QR https://www.arca.gob.ar/fe/qr/", body, StringComparison.Ordinal);
        Assert.Contains(built.QrUrl, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenderAsync_ShortPayload_IncludesCaeAndQr()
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
