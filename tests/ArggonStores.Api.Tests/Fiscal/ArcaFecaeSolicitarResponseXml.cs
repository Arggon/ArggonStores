using System.Globalization;
using System.Text;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Tests.Fiscal;

/// <summary>
/// Scrubbed FECAESolicitar response fixtures in the official WSFEv1 shape.
/// Source: ARCA "Manual para el desarrollador", RG 4291 – Proyecto FE v4.8,
/// revisión correspondiente al 1 de diciembre de 2026,
/// https://www.arca.gob.ar/fe/ayuda/documentos/wsfev1-RG-4291.pdf
/// (same file at https://www.afip.gob.ar/fe/ayuda/documentos/wsfev1-RG-4291.pdf).
/// Section: "Método de autorización de comprobantes electrónicos por CAE (FECAESolicitar)"
/// — "Mensaje de respuesta" (FeCabResp / FeDetResp / FECAEDetResponse with CbteDesde,
/// CbteHasta, no ImpTotal or CbteNro) and "Ejemplos", Ejemplo 1.
/// Dummy CUIT/CAE values; no Token/Sign.
/// </summary>
public static class ArcaFecaeSolicitarResponseXml
{
    public const string ManualTitle = "RG 4291 – Proyecto FE v4.8";
    public const string ManualRevision = "1 de diciembre de 2026";
    public const string ManualUrl = "https://www.arca.gob.ar/fe/ayuda/documentos/wsfev1-RG-4291.pdf";
    public const string ManualSection =
        "FECAESolicitar — Mensaje de respuesta / Ejemplos (Ejemplo 1)";

    /// <summary>
    /// Official Ejemplo 1 response from the v4.8 manual, typographic quotes normalized to ASCII.
    /// Fields and nesting are unchanged: FeCabResp has no Cuit (the example omits it);
    /// FchProceso is the 8-character value printed in the manual; no ImpTotal / CbteNro;
    /// CAE lives on FECAEDetResponse. Dummy CAE 41124578989845 as published.
    /// </summary>
    public const string OfficialEjemplo1 = """
        <soap:Envelope xmlns:soap="http://www.w3.org/2003/05/soap-envelope" xmlns:ar="http://ar.gov.afip.dif.fev1/">
          <soap:Header/>
          <soap:Body>
            <FECAESolicitarResponse>
              <FECAESolicitarResult>
                <FeCabResp>
                  <PtoVta>12</PtoVta>
                  <CbteTipo>1</CbteTipo>
                  <FchProceso>20100902</FchProceso>
                  <CantReg>1</CantReg>
                  <Resultado>A</Resultado>
                  <Reproceso>N</Reproceso>
                </FeCabResp>
                <FeDetResp>
                  <FECAEDetResponse>
                    <Concepto>1</Concepto>
                    <DocTipo>80</DocTipo>
                    <DocNro>20111111112</DocNro>
                    <CbteDesde>1</CbteDesde>
                    <CbteHasta>1</CbteHasta>
                    <CbteFch>20100903</CbteFch>
                    <Resultado>A</Resultado>
                    <CAE>41124578989845</CAE>
                    <CAEFchVto>20100913</CAEFchVto>
                  </FECAEDetResponse>
                </FeDetResp>
              </FECAESolicitarResult>
            </FECAESolicitarResponse>
          </soap:Body>
        </soap:Envelope>
        """;

    public static string BuildAuthorized(PlatformCaeRequest request, string cae, DateOnly caeFchVto) =>
        BuildAuthorized(
            issuerCuit: request.IssuerCuit,
            ptoVta: request.PtoVta,
            cbteTipo: request.CbteTipo,
            cbteNro: request.CbteNro,
            docTipo: request.ReceiverDocTipo ?? 80,
            docNro: request.ReceiverDocNro ?? 0,
            concepto: request.Concepto,
            cbteFch: request.CbteFch,
            cae: cae,
            caeFchVto: caeFchVto);

    public static string BuildAuthorized(
        string issuerCuit,
        int ptoVta,
        int cbteTipo,
        long cbteNro,
        int docTipo,
        long docNro,
        int concepto,
        DateOnly cbteFch,
        string cae,
        DateOnly caeFchVto,
        string cabResultado = "A",
        string detResultado = "A",
        long? cbteHasta = null,
        bool envelope = true,
        bool prefixed = false,
        string? detExtraInnerXml = null)
    {
        var hasta = cbteHasta ?? cbteNro;
        var fch = cbteFch.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var vto = caeFchVto.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var proceso = cbteFch.ToDateTime(new TimeOnly(12, 0, 0)).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var p = prefixed ? "ar:" : "";

        var body = new StringBuilder();
        body.Append($"<{p}FECAESolicitarResponse>");
        body.Append($"<{p}FECAESolicitarResult>");
        body.Append($"<{p}FeCabResp>");
        body.Append($"<{p}Cuit>{issuerCuit}</{p}Cuit>");
        body.Append($"<{p}PtoVta>{ptoVta}</{p}PtoVta>");
        body.Append($"<{p}CbteTipo>{cbteTipo}</{p}CbteTipo>");
        body.Append($"<{p}FchProceso>{proceso}</{p}FchProceso>");
        body.Append($"<{p}CantReg>1</{p}CantReg>");
        body.Append($"<{p}Resultado>{cabResultado}</{p}Resultado>");
        body.Append($"<{p}Reproceso>N</{p}Reproceso>");
        body.Append($"</{p}FeCabResp>");
        body.Append($"<{p}FeDetResp>");
        body.Append($"<{p}FECAEDetResponse>");
        body.Append($"<{p}Concepto>{concepto}</{p}Concepto>");
        body.Append($"<{p}DocTipo>{docTipo}</{p}DocTipo>");
        body.Append($"<{p}DocNro>{docNro}</{p}DocNro>");
        body.Append($"<{p}CbteDesde>{cbteNro}</{p}CbteDesde>");
        body.Append($"<{p}CbteHasta>{hasta}</{p}CbteHasta>");
        body.Append($"<{p}CbteFch>{fch}</{p}CbteFch>");
        body.Append($"<{p}Resultado>{detResultado}</{p}Resultado>");
        body.Append($"<{p}CAE>{cae}</{p}CAE>");
        body.Append($"<{p}CAEFchVto>{vto}</{p}CAEFchVto>");
        if (!string.IsNullOrEmpty(detExtraInnerXml))
            body.Append(detExtraInnerXml);
        body.Append($"</{p}FECAEDetResponse>");
        body.Append($"</{p}FeDetResp>");
        body.Append($"</{p}FECAESolicitarResult>");
        body.Append($"</{p}FECAESolicitarResponse>");

        if (!envelope)
            return body.ToString();

        var ns = prefixed
            ? """ xmlns:soap="http://www.w3.org/2003/05/soap-envelope" xmlns:ar="http://ar.gov.afip.dif.fev1/" """
            : """ xmlns:soap="http://www.w3.org/2003/05/soap-envelope" xmlns:ar="http://ar.gov.afip.dif.fev1/" """;
        return $"<soap:Envelope{ns}><soap:Header/><soap:Body>{body}</soap:Body></soap:Envelope>";
    }

    /// <summary>Scrubbed FECAESolicitar request (no Auth/Token/Sign) for the fiscal archive.</summary>
    public static string BuildRequest(PlatformCaeRequest request)
    {
        var fch = request.CbteFch.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var total = request.ImpTotal.ToString("0.00", CultureInfo.InvariantCulture);
        return "<FECAESolicitar>"
            + "<FeCAEReq>"
            + $"<FeCabReq><CantReg>1</CantReg><PtoVta>{request.PtoVta}</PtoVta><CbteTipo>{request.CbteTipo}</CbteTipo></FeCabReq>"
            + "<FeDetReq><FECAEDetRequest>"
            + $"<Concepto>{request.Concepto}</Concepto>"
            + $"<DocTipo>{request.ReceiverDocTipo}</DocTipo>"
            + $"<DocNro>{request.ReceiverDocNro}</DocNro>"
            + $"<CbteDesde>{request.CbteNro}</CbteDesde>"
            + $"<CbteHasta>{request.CbteNro}</CbteHasta>"
            + $"<CbteFch>{fch}</CbteFch>"
            + $"<ImpTotal>{total}</ImpTotal>"
            + "</FECAEDetRequest></FeDetReq>"
            + "</FeCAEReq>"
            + "</FECAESolicitar>";
    }
}
