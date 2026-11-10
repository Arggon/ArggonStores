using System.Globalization;
using System.Xml;

namespace ArggonStores.Domain.Fiscal;

/// <summary>
/// #1256 Security: hardened typed parse of an FECAE authorize response.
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
        long? CbteNro,
        long? DocNro,
        decimal? ImpTotal);

    public enum FailureKind
    {
        None = 0,
        UntrustedParse = 1,
        MissingRequired = 2,
        FieldMismatch = 3,
    }

    public readonly record struct Outcome(Parsed? Value, FailureKind Failure);

    /// <summary>
    /// Parse FECAE authorize XML. On DOCTYPE/DTD/malformed input returns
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

        var resultado = FirstLocalText(doc, "Resultado");
        var cae = FirstLocalText(doc, "CAE") ?? FirstLocalText(doc, "Cae");
        var caeVtoRaw = FirstLocalText(doc, "CAEFchVto") ?? FirstLocalText(doc, "CaeFchVto");
        if (string.IsNullOrWhiteSpace(resultado)
            || string.IsNullOrWhiteSpace(cae)
            || string.IsNullOrWhiteSpace(caeVtoRaw)
            || !TryParseArcaDate(caeVtoRaw, out var caeVto))
        {
            return new Outcome(null, FailureKind.MissingRequired);
        }

        return new Outcome(
            new Parsed(
                Resultado: resultado.Trim(),
                Cae: cae.Trim(),
                CaeFchVto: caeVto,
                PtoVta: TryParseInt(FirstLocalText(doc, "PtoVta")),
                CbteTipo: TryParseInt(FirstLocalText(doc, "CbteTipo")),
                CbteNro: TryParseLong(FirstLocalText(doc, "CbteNro")),
                DocNro: TryParseLong(FirstLocalText(doc, "DocNro")),
                ImpTotal: TryParseDecimal(FirstLocalText(doc, "ImpTotal"))),
            FailureKind.None);
    }

    /// <summary>
    /// Resultado must be A; CAE/vto present (already); PtoVta/CbteTipo/CbteNro/DocNro/ImpTotal must match.
    /// </summary>
    public static FailureKind ValidateAgainstInvoice(
        Parsed parsed,
        int expectedPtoVta,
        int expectedCbteTipo,
        long expectedCbteNro,
        long? expectedDocNro,
        decimal expectedImpTotal)
    {
        if (!string.Equals(parsed.Resultado, "A", StringComparison.OrdinalIgnoreCase))
            return FailureKind.MissingRequired;
        if (parsed.PtoVta is null || parsed.PtoVta.Value != expectedPtoVta)
            return FailureKind.FieldMismatch;
        if (parsed.CbteTipo is null || parsed.CbteTipo.Value != expectedCbteTipo)
            return FailureKind.FieldMismatch;
        if (parsed.CbteNro is null || parsed.CbteNro.Value != expectedCbteNro)
            return FailureKind.FieldMismatch;
        if (expectedDocNro is not null
            && (parsed.DocNro is null || parsed.DocNro.Value != expectedDocNro.Value))
            return FailureKind.FieldMismatch;
        if (parsed.ImpTotal is null || parsed.ImpTotal.Value != expectedImpTotal)
            return FailureKind.FieldMismatch;
        return FailureKind.None;
    }

    private static string? FirstLocalText(XmlNode node, string localName)
    {
        if (node.NodeType == XmlNodeType.Element
            && string.Equals(node.LocalName, localName, StringComparison.OrdinalIgnoreCase))
        {
            var text = node.InnerText?.Trim();
            if (!string.IsNullOrEmpty(text))
                return text;
        }

        foreach (XmlNode child in node.ChildNodes)
        {
            var found = FirstLocalText(child, localName);
            if (found is not null)
                return found;
        }

        return null;
    }

    private static bool TryParseArcaDate(string raw, out DateOnly date)
    {
        // ARCA uses yyyy-MM-dd or yyyyMMdd.
        if (DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        if (DateOnly.TryParseExact(raw.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;
        date = default;
        return false;
    }

    private static int? TryParseInt(string? raw) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static long? TryParseLong(string? raw) =>
        long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static decimal? TryParseDecimal(string? raw) =>
        decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
}
