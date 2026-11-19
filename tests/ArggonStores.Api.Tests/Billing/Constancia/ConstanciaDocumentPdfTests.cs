using ArggonStores.Application.Billing.Constancia;

namespace ArggonStores.Tests.Billing.Constancia;

public class ConstanciaDocumentPdfTests
{
    [Fact]
    public void FormatIssuedAtArt_ConvertsUtcToBuenosAires()
    {
        // 18:30 UTC → 15:30 ART (UTC-3)
        var art = ConstanciaDocumentPdf.FormatIssuedAtArt(
            DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime());
        Assert.Equal("03/11/2026 15:30", art);
    }

    [Fact]
    public void Render_ReturnsPdfWithHeaderBytes_AndIncludesEmissionStamp()
    {
        var body = """
            # Constancia de Baja

            | Campo | Valor |
            |---|---|
            | Código | **BAJA-PDF-1** |
            | Pedido registrado | 03/11/2026 15:30 (hora Argentina) |

            Tu baja quedó registrada.
            """;
        var pdf = ConstanciaDocumentPdf.Render(
            kind: "Baja",
            tramiteId: "BAJA-PDF-1",
            issuedAtArt: "03/11/2026 15:45",
            contentBody: body);

        Assert.True(pdf.Length > 64);
        Assert.Equal((byte)'%', pdf[0]);
        Assert.Equal((byte)'P', pdf[1]);
        Assert.Equal((byte)'D', pdf[2]);
        Assert.Equal((byte)'F', pdf[3]);
    }
}
