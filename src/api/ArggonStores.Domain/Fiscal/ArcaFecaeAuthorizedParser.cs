using System.Globalization;
using System.Xml;

namespace ArggonStores.Domain.Fiscal;

/// <summary>
/// #1256 Security: hardened typed parse of an FECAESolicitar response.
/// Shape follows ARCA WSFEv1 "Manual para el desarrollador" RG 4291 – Proyecto FE v4.8
/// (revisión 1 de diciembre de 2026), sección FECAESolicitar — Mensaje de respuesta / Ejemplos.
/// DTD prohibited (<see cref="ArcaXmlSanitizer.CreateReaderSettings"/>); no regex / lenient fallback.
/// </summary>
public static class ArcaFecaeAuthorizedParser
{
    public sealed record Parsed(
        string Resultado,
        string Cae,
        DateOnly CaeFchVto,
        int? PtoVta,
        int? CbteTipo,
        long? CbteDesde,
        long? CbteHasta,
        long? DocNro);

    public enum FailureKind
    {
        None = 0,
        UntrustedParse = 1,
        MissingRequired = 2,
        FieldMismatch = 3,
    }

    public readonly record struct Outcome(Parsed? Value, FailureKind Failure);

    /// <summary>
    /// Parse FECAESolicitar response XML. On DOCTYPE/DTD/malformed input returns
    /// <see cref="FailureKind.UntrustedParse"/> (never throws for those).
    /// </summary>
    public static Outcome TryParse(string? responseXml)
    {
        if (string.IsNullOrWhiteSpace(responseXml))
            return new Outcome(null, FailureKind.UntrustedParse);

        XmlDocument doc;
        try
        {
            if (System.Text.Encoding.UTF8.GetByteCount(responseXml) > ArcaXmlSanitizer.MaxUtf8Bytes)
                return new Outcome(null, FailureKind.UntrustedParse);

            var settings = ArcaXmlSanitizer.CreateReaderSettings();
            using var reader = XmlReader.Create(new StringReader(responseXml), settings);
            doc = new XmlDocument { XmlResolver = null };
            doc.Load(reader);
        }
        catch (XmlException)
        {
            return new Outcome(null, FailureKind.UntrustedParse);
        }

        var cab = FindSingleElement(doc, "FeCabResp");
        var det = FindSingleElement(doc, "FECAEDetResponse");
        if (cab is null || det is null)
            return new Outcome(null, FailureKind.MissingRequired);

        // Resultado, CAE and CAEFchVto come from the detail item — not the first match in the document
        // (FeCabResp also has Resultado; a header "A" must not authorize a rejected detail).
        var resultado = ChildLocalText(det, "Resultado");
        var cae = ChildLocalText(det, "CAE");
        var caeVtoRaw = ChildLocalText(det, "CAEFchVto");
        var cbteDesde = TryParseLong(ChildLocalText(det, "CbteDesde"));
        var cbteHasta = TryParseLong(ChildLocalText(det, "CbteHasta"));
        var docNro = TryParseLong(ChildLocalText(det, "DocNro"));
        var ptoVta = TryParseInt(ChildLocalText(cab, "PtoVta"));
        var cbteTipo = TryParseInt(ChildLocalText(cab, "CbteTipo"));

        if (string.IsNullOrWhiteSpace(resultado)
            || string.IsNullOrWhiteSpace(cae)
            || !IsFourteenDigitCae(cae)
            || string.IsNullOrWhiteSpace(caeVtoRaw)
            || !TryParseArcaDate(caeVtoRaw, out var caeVto)
            || cbteDesde is null
            || cbteHasta is null)
        {
            return new Outcome(null, FailureKind.MissingRequired);
        }

        return new Outcome(
            new Parsed(
                Resultado: resultado.Trim(),
                Cae: cae.Trim(),
                CaeFchVto: caeVto,
                PtoVta: ptoVta,
                CbteTipo: cbteTipo,
                CbteDesde: cbteDesde,
                CbteHasta: cbteHasta,
                DocNro: docNro),
            FailureKind.None);
    }

    /// <summary>
    /// Detail Resultado must be A; PtoVta/CbteTipo come from FeCabResp; CbteDesde == CbteHasta == expected number.
    /// ImpTotal is not in the FECAESolicitar response and is not checked here.
    /// </summary>
    public static FailureKind ValidateAgainstInvoice(
        Parsed parsed,
        int expectedPtoVta,
        int expectedCbteTipo,
        long expectedCbteNro,
        long? expectedDocNro)
    {
        if (!string.Equals(parsed.Resultado, "A", StringComparison.OrdinalIgnoreCase))
            return FailureKind.MissingRequired;
        if (parsed.PtoVta is null || parsed.PtoVta.Value != expectedPtoVta)
            return FailureKind.FieldMismatch;
        if (parsed.CbteTipo is null || parsed.CbteTipo.Value != expectedCbteTipo)
            return FailureKind.FieldMismatch;
        if (parsed.CbteDesde is null
            || parsed.CbteHasta is null
            || parsed.CbteDesde.Value != parsed.CbteHasta.Value
            || parsed.CbteDesde.Value != expectedCbteNro)
        {
            return FailureKind.FieldMismatch;
        }
        if (expectedDocNro is not null
            && (parsed.DocNro is null || parsed.DocNro.Value != expectedDocNro.Value))
            return FailureKind.FieldMismatch;
        return FailureKind.None;
    }

    internal static bool IsFourteenDigitCae(string? cae)
    {
        if (string.IsNullOrWhiteSpace(cae))
            return false;
        var trimmed = cae.Trim();
        return trimmed.Length == 14 && trimmed.All(char.IsAsciiDigit);
    }

    private static XmlElement? FindSingleElement(XmlNode node, string localName)
    {
        XmlElement? found = null;
        if (!TryWalkSingle(node, localName, ref found))
            return null;
        return found;
    }

    private static bool TryWalkSingle(XmlNode node, string localName, ref XmlElement? found)
    {
        if (node is XmlElement el
            && string.Equals(el.LocalName, localName, StringComparison.OrdinalIgnoreCase))
        {
            if (found is not null)
                return false;
            found = el;
        }

        foreach (XmlNode child in node.ChildNodes)
        {
            if (!TryWalkSingle(child, localName, ref found))
                return false;
        }

        return true;
    }

    private static string? ChildLocalText(XmlElement parent, string localName)
    {
        foreach (XmlNode child in parent.ChildNodes)
        {
            if (child is XmlElement el
                && string.Equals(el.LocalName, localName, StringComparison.OrdinalIgnoreCase))
            {
                var text = el.InnerText?.Trim();
                if (!string.IsNullOrEmpty(text))
                    return text;
            }
        }

        return null;
    }

    private static bool TryParseArcaDate(string raw, out DateOnly date)
    {
        // Official WSFEv1 dates are yyyyMMdd (CAEFchVto / CbteFch). Also accept yyyy-MM-dd.
        if (DateOnly.TryParseExact(raw.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        if (DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        date = default;
        return false;
    }

    private static int? TryParseInt(string? raw) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static long? TryParseLong(string? raw) =>
        long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
}
