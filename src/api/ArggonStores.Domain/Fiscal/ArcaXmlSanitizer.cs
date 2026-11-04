using System.Xml;

namespace ArggonStores.Domain.Fiscal;

/// <summary>
/// #974 Legal S1 / Security P3 — strip WSAA Token/Sign before persisting ARCA/WSFE XML.
/// Parse is XXE-safe (<see cref="DtdProcessing.Prohibit"/>, <c>XmlResolver = null</c>).
/// Worker/consult client MUST call this (or equivalent) before SaveChanges; domain Create paths also sanitize.
/// </summary>
public static class ArcaXmlSanitizer
{
    private static readonly HashSet<string> SecretLocalNames = new(StringComparer.Ordinal)
    {
        "Token",
        "Sign",
    };

    /// <summary>
    /// Returns sanitized XML, or null when input is null/whitespace.
    /// Throws <see cref="XmlException"/> on malformed input or undeclared-entity XXE attempts (fail closed).
    /// </summary>
    public static string? SanitizeForStore(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return null;

        var settings = CreateReaderSettings();
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var doc = new XmlDocument { XmlResolver = null };
        doc.Load(reader);

        if (doc.DocumentElement is not null)
            RemoveSecretElements(doc.DocumentElement);

        var result = doc.OuterXml;
        if (ContainsSecretTags(result))
            throw new XmlException("ARCA XML still contains WSAA Token/Sign after sanitization.");
        return result;
    }

    /// <summary>True when raw text still looks like it contains Token/Sign elements.</summary>
    public static bool ContainsSecretTags(string? xml)
    {
        if (string.IsNullOrEmpty(xml))
            return false;
        // Match <Token / <xxx:Token / </Token etc. Case-sensitive local names per WSAA.
        return System.Text.RegularExpressions.Regex.IsMatch(
            xml,
            @"</?\s*([\w.-]+:)?(Token|Sign)(\s|>|/)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    public static XmlReaderSettings CreateReaderSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        MaxCharactersFromEntities = 0,
        MaxCharactersInDocument = 1_048_576,
    };

    private static void RemoveSecretElements(XmlNode node)
    {
        // Snapshot children — RemoveChild mutates the list.
        var children = node.ChildNodes.Cast<XmlNode>().ToList();
        foreach (var child in children)
        {
            if (child.NodeType == XmlNodeType.Element
                && SecretLocalNames.Contains(child.LocalName))
            {
                node.RemoveChild(child);
                continue;
            }

            if (child.HasChildNodes)
                RemoveSecretElements(child);
        }
    }
}
