using System.Text;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Invoicing;

public class PlatformArcaQrPayloadBuilderTests
{
    private static PlatformArcaQrPayload ValidPayload(decimal importe = 14999.99m) => new(
        Fecha: new DateOnly(2026, 11, 3),
        IssuerCuit: "20-12345678-6",
        PtoVta: 3,
        TipoCmp: PlatformFacturaCMoney.FacturaCCbteTipo,
        NroCmp: 42,
        Importe: importe,
        Moneda: PlatformFacturaCMoney.PesMonId,
        Ctz: PlatformFacturaCMoney.PesCotizacion,
        TipoDocRec: PlatformFacturaCMoney.ReceiverDocTipoCuit,
        NroDocRec: 30712345671L,
        TipoCodAut: PlatformArcaQrPayloadBuilder.TipoCodAutCae,
        CodAut: "12345678901234");

    [Fact]
    public void Build_RoundTrips_JsonFields_AndDefaultHost()
    {
        var built = PlatformArcaQrPayloadBuilder.Build(ValidPayload());
        Assert.StartsWith("https://www.arca.gob.ar/fe/qr/?p=", built.QrUrl, StringComparison.Ordinal);

        var parsed = PlatformArcaQrPayloadBuilder.Parse(built.QrJson);
        Assert.Equal(1, parsed.ver);
        Assert.Equal("2026-11-03", parsed.fecha);
        Assert.Equal(20123456786L, parsed.cuit);
        Assert.Equal(3, parsed.ptoVta);
        Assert.Equal(11, parsed.tipoCmp);
        Assert.Equal(42L, parsed.nroCmp);
        Assert.Equal(14999.99m, parsed.importe);
        Assert.Equal("PES", parsed.moneda);
        Assert.Equal(1m, parsed.ctz);
        Assert.Equal(80, parsed.tipoDocRec);
        Assert.Equal(30712345671L, parsed.nroDocRec);
        Assert.Equal("E", parsed.tipoCodAut);
        Assert.Equal(12345678901234L, parsed.codAut);

        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(built.Base64Payload));
        Assert.Equal(built.QrJson, decoded);
    }

    [Fact]
    public void Build_Rejects_InvalidCuit_AndNonArsScale()
    {
        Assert.Throws<ArgumentException>(() =>
            PlatformArcaQrPayloadBuilder.Build(ValidPayload() with { IssuerCuit = "20123456785" }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlatformArcaQrPayloadBuilder.Build(ValidPayload(importe: 10.999m)));
        Assert.Throws<ArgumentException>(() =>
            PlatformArcaQrPayloadBuilder.Build(ValidPayload() with { CodAut = "123" }));
    }
}
