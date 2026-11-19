using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace ArggonStores.Domain.Fiscal;

/// <summary>
/// #974 Legal S1 / Security P2 — strip WSAA Token/Sign before persisting ARCA/WSFE XML.
/// Parse is XXE-safe (<see cref="DtdProcessing.Prohibit"/>, <c>XmlResolver = null</c>).
/// Worker/consult client MUST call this (or equivalent) before SaveChanges; domain Create paths also sanitize.
/// </summary>
public static class ArcaXmlSanitizer
{
    /// <summary>Matches DB <c>octet_length &lt;= 1 MiB</c> CHECKs (Security P3 alignment).</summary>
    public const int MaxUtf8Bytes = 1_048_576;

    private static readonly HashSet<string> SecretLocalNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Token",
        "Sign",
    };

    private static readonly Regex SecretTagRegex = new(
        @"</?\s*([\w.-]+:)?(token|sign)(\s|>|/)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SecretInDecodedTextRegex = new(
        @"<\s*([\w.-]+:)?(token|sign)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Returns sanitized XML, or null when input is null/whitespace.
    /// Throws <see cref="XmlException"/> on malformed input, DTD/XXE, oversized docs,
    /// or when Token/Sign remain after sanitization (fail closed).
    /// </summary>
    public static string? SanitizeForStore(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return null;

        var doc = LoadDocument(xml);
        if (doc.DocumentElement is not null)
            RemoveSecrets(doc.DocumentElement);

        AssertNoResidualSecrets(doc);
        return doc.OuterXml;
    }

    /// <summary>
    /// Soft-fail for reconcile loops on malformed / oversized / DTD input (<c>false</c>,
    /// <paramref name="sanitized"/> = null). Residual Token/Sign after a successful parse
    /// still throws — credentials never soft-fail.
    /// </summary>
    public static bool TrySanitizeForStore(string? xml, out string? sanitized)
    {
        sanitized = null;
        if (string.IsNullOrWhiteSpace(xml))
            return true;

        XmlDocument doc;
        try
        {
            doc = LoadDocument(xml);
        }
        catch (XmlException)
        {
            return false;
        }

        if (doc.DocumentElement is not null)
            RemoveSecrets(doc.DocumentElement);

        AssertNoResidualSecrets(doc); // throws on credentials — fail closed
        sanitized = doc.OuterXml;
        return true;
    }

    /// <summary>True when raw text still looks like it contains Token/Sign elements (any casing / prefix).</summary>
    public static bool ContainsSecretTags(string? xml)
    {
        if (string.IsNullOrEmpty(xml))
            return false;
        return SecretTagRegex.IsMatch(xml);
    }

    public static XmlReaderSettings CreateReaderSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        MaxCharactersFromEntities = 0,
        MaxCharactersInDocument = MaxUtf8Bytes,
    };

    private static XmlDocument LoadDocument(string xml)
    {
        if (Encoding.UTF8.GetByteCount(xml) > MaxUtf8Bytes)
            throw new XmlException("ARCA XML exceeds 1 MiB UTF-8 byte cap.");

        var settings = CreateReaderSettings();
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var doc = new XmlDocument { XmlResolver = null };
        doc.Load(reader);
        return doc;
    }

    private static void AssertNoResidualSecrets(XmlDocument doc)
    {
        RejectProcessingInstructions(doc);
        if (ContainsSecretTags(doc.OuterXml) || ContainsSecretInDecodedText(doc))
            throw new XmlException("ARCA XML still contains WSAA Token/Sign after sanitization.");
    }

    /// <summary>Security P3: processing instructions are unexpected in ARCA bodies — fail closed.</summary>
    private static void RejectProcessingInstructions(XmlNode node)
    {
        if (node.NodeType == XmlNodeType.ProcessingInstruction)
            throw new XmlException("ARCA XML must not contain processing instructions.");
        foreach (XmlNode child in node.ChildNodes)
            RejectProcessingInstructions(child);
    }

    private static void RemoveSecrets(XmlNode node)
    {
        if (node.Attributes is not null)
        {
            var toRemove = new List<XmlAttribute>();
            foreach (XmlAttribute attr in node.Attributes)
            {
                if (SecretLocalNames.Contains(attr.LocalName))
                    toRemove.Add(attr);
            }
            foreach (var attr in toRemove)
                node.Attributes.Remove(attr);
        }

        var children = node.ChildNodes.Cast<XmlNode>().ToList();
        foreach (var child in children)
        {
            if (child.NodeType == XmlNodeType.Element
                && SecretLocalNames.Contains(child.LocalName))
            {
                node.RemoveChild(child);
                continue;
            }

            if (child.HasChildNodes || (child.Attributes?.Count ?? 0) > 0)
                RemoveSecrets(child);
        }
    }

    private static bool ContainsSecretInDecodedText(XmlDocument doc)
    {
        foreach (var text in EnumerateTextLike(doc.DocumentElement))
        {
            if (SecretInDecodedTextRegex.IsMatch(text))
                return true;
        }
        return false;
    }

    private static IEnumerable<string> EnumerateTextLike(XmlNode? node)
    {
        if (node is null)
            yield break;
        if (node.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace)
        {
            if (!string.IsNullOrEmpty(node.Value))
                yield return node.Value;
        }

        // Security P3: also scan attribute values for escaped Token/Sign markup.
        if (node.Attributes is not null)
        {
            foreach (XmlAttribute attr in node.Attributes)
            {
                if (!string.IsNullOrEmpty(attr.Value))
                    yield return attr.Value;
            }
        }

        foreach (XmlNode child in node.ChildNodes)
        {
            foreach (var t in EnumerateTextLike(child))
                yield return t;
        }
    }
}
