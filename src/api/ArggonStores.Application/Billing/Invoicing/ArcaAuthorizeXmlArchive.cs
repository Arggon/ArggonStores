using System.Security.Cryptography;
using System.Text;
using System.Xml;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #1256 Security: archive-side sanitize for authorize XML.
/// DOCTYPE/DTD/parse failures are handled by the typed FECAE parser (Unknown path) for the response.
/// Request XML is not typed-parsed; sanitize failures → null XML + audit marker (never the body).
/// The marker is logged only — it is not written to ARCA Observations.
/// </summary>
public static class ArcaAuthorizeXmlArchive
{
    public const string MarkerPrefix = "XmlSanitizeFailed";
    public const string ReasonResidualTokenSign = "ResidualTokenSign";
    public const string ReasonDtdProhibited = "DtdProhibited";
    public const string ReasonOversized = "Oversized";
    public const string ReasonProcessingInstruction = "ProcessingInstruction";
    public const string ReasonMalformed = "Malformed";

    public readonly record struct ArchiveResult(string? SanitizedXml, string? AuditMarker, bool ScrubFailed);

    public static ArchiveResult SanitizeForAuthorizeArchive(string? rawXml, ILogger logger, string field, Guid invoiceId)
    {
        if (string.IsNullOrWhiteSpace(rawXml))
            return new ArchiveResult(null, null, ScrubFailed: false);

        try
        {
            return new ArchiveResult(ArcaXmlSanitizer.SanitizeForStore(rawXml), null, ScrubFailed: false);
        }
        catch (XmlException ex)
        {
            var sha = Sha256Hex(rawXml);
            var reason = ClassifySanitizeFailure(ex);
            var marker = $"{MarkerPrefix};reason={reason};field={field};sha256={sha}";
            // Alert-worthy Error — never log body / Token / Sign values.
            logger.LogError(
                "ARCA {Field} XML sanitize failed for invoice {InvoiceId} (reason={Reason}); persisting null XML with audit marker (raw body not logged, sha256={Sha256})",
                field,
                invoiceId,
                reason,
                sha);
            return new ArchiveResult(null, marker, ScrubFailed: true);
        }
    }

    /// <summary>
    /// Map the sanitizer's <see cref="XmlException"/> to a stable audit reason.
    /// A DOCTYPE, oversized, PI or malformed request must not be labelled ResidualTokenSign.
    /// </summary>
    public static string ClassifySanitizeFailure(XmlException ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        var message = ex.Message;
        if (message.Contains("Token/Sign", StringComparison.OrdinalIgnoreCase))
            return ReasonResidualTokenSign;
        if (message.Contains("1 MiB", StringComparison.OrdinalIgnoreCase)
            || message.Contains("exceeds", StringComparison.OrdinalIgnoreCase))
            return ReasonOversized;
        if (message.Contains("processing instruction", StringComparison.OrdinalIgnoreCase))
            return ReasonProcessingInstruction;
        if (message.Contains("DTD", StringComparison.OrdinalIgnoreCase)
            || message.Contains("DOCTYPE", StringComparison.OrdinalIgnoreCase))
            return ReasonDtdProhibited;
        return ReasonMalformed;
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
