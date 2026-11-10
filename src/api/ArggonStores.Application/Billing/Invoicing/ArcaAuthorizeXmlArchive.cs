using System.Security.Cryptography;
using System.Text;
using System.Xml;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #1256 Security: archive-side sanitize for authorize XML.
/// DOCTYPE/DTD/parse failures are handled by the typed FECAE parser (Unknown path).
/// Residual Token/Sign after a clean typed parse → null XML + audit marker (never the body).
/// </summary>
public static class ArcaAuthorizeXmlArchive
{
    public const string MarkerPrefix = "XmlSanitizeFailed";
    public const string ReasonResidualTokenSign = "ResidualTokenSign";

    public readonly record struct ArchiveResult(string? SanitizedXml, string? AuditMarker, bool ScrubFailed);

    public static ArchiveResult SanitizeForAuthorizeArchive(string? rawXml, ILogger logger, string field, Guid invoiceId)
    {
        if (string.IsNullOrWhiteSpace(rawXml))
            return new ArchiveResult(null, null, ScrubFailed: false);

        try
        {
            return new ArchiveResult(ArcaXmlSanitizer.SanitizeForStore(rawXml), null, ScrubFailed: false);
        }
        catch (XmlException)
        {
            var sha = Sha256Hex(rawXml);
            var marker = $"{MarkerPrefix};reason={ReasonResidualTokenSign};field={field};sha256={sha}";
            // Alert-worthy Error — never log body / Token / Sign values.
            logger.LogError(
                "ARCA {Field} Token/Sign scrub failed for invoice {InvoiceId}; persisting null XML with audit marker (raw body not logged, sha256={Sha256})",
                field,
                invoiceId,
                sha);
            return new ArchiveResult(null, marker, ScrubFailed: true);
        }
    }

    /// <summary>Store-side defense: never throw; never persist unsanitized XML.</summary>
    public static string? SanitizeOrNullForStore(string? xml, ILogger logger, string field, Guid invoiceId)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return null;
        try
        {
            return ArcaXmlSanitizer.SanitizeForStore(xml);
        }
        catch (XmlException)
        {
            logger.LogWarning(
                "ARCA {Field} store-side sanitize failed for invoice {InvoiceId}; writing null (raw body not logged)",
                field,
                invoiceId);
            return null;
        }
    }

    public static string Sha256Hex(string raw)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
