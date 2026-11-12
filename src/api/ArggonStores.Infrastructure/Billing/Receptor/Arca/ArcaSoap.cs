using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>
/// Failure of a WSAA/FEParam call. Messages are safe to log: they carry an HTTP status or a
/// sanitized ARCA code/detail, never the request/response body and never Token/Sign.
/// </summary>
public class ArcaServiceException : Exception
{
    public ArcaServiceException(string message)
        : base(message)
    {
    }

    public ArcaServiceException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Terminal credential/configuration problem (missing certificate, unreadable file, CUIT
/// mismatch). Not retried: the source fails closed (cache or 503), never fabricates.
/// </summary>
public sealed class ArcaConfigurationException : ArcaServiceException
{
    public ArcaConfigurationException(string message)
        : base(message)
    {
    }

    public ArcaConfigurationException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// WSAA answered that a valid access ticket already exists for the holder/service. The caller may
/// reuse an unexpired cached ticket; it must never loop on <c>loginCms</c> (design-771 §3 step 4).
/// </summary>
public sealed class ArcaTicketAlreadyValidException : ArcaServiceException
{
    public ArcaTicketAlreadyValidException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Thin, non-logging SOAP transport. One <see cref="HttpClient"/> per adapter instance (the
/// adapter is a singleton and calls ARCA infrequently); tests inject a fake
/// <see cref="HttpMessageHandler"/> through this type so no network is ever required in CI.
/// </summary>
public sealed class ArcaSoapHttpClient : IDisposable
{
    private readonly HttpClient _http;

    public ArcaSoapHttpClient(HttpClient http) => _http = http;

    public async Task<string> PostAsync(
        Uri endpoint,
        string? soapAction,
        string envelope,
        string operation,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(envelope, Encoding.UTF8),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
        if (soapAction is not null)
            request.Headers.TryAddWithoutValidation("SOAPAction", soapAction);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient.Timeout surfaces as a cancellation that the caller did not request.
            throw new ArcaServiceException($"{operation}: ARCA request timed out.");
        }
        catch (HttpRequestException ex)
        {
            throw new ArcaServiceException($"{operation}: ARCA transport failure.", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new ArcaServiceException(
                    $"{operation}: ARCA returned HTTP {(int)response.StatusCode} ({response.StatusCode}).");
            return body;
        }
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>ARCA error block (SOAP fault or WSFEv1 <c>Errors/Err</c>).</summary>
internal sealed record ArcaSoapError(string? Code, string? Message);

/// <summary>
/// XXE-safe, namespace-tolerant parsing for ARCA SOAP bodies. Reuses
/// <see cref="ArcaXmlSanitizer.CreateReaderSettings"/> (<c>DtdProcessing.Prohibit</c>,
/// <c>XmlResolver = null</c>, 1 MiB cap) and never logs or returns the raw body.
/// </summary>
internal static partial class ArcaSoap
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SecretPair = new(
        @"(?i)\b(token|sign|password|certificatep12|p12)\b\s*[:=]?\s*\S+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static XDocument Parse(string? xml, string operation)
    {
        if (string.IsNullOrWhiteSpace(xml))
            throw new ArcaServiceException($"{operation}: ARCA returned an empty body.");

        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), ArcaXmlSanitizer.CreateReaderSettings());
            return XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException ex)
        {
            // Never include the body (it may carry credentials) — only the parser failure.
            throw new ArcaServiceException($"{operation}: ARCA returned malformed or unsafe XML.", ex);
        }
    }

    public static IEnumerable<XElement> ByLocalName(XContainer root, string localName) =>
        root.Descendants().Where(e => string.Equals(e.Name.LocalName, localName, StringComparison.Ordinal));

    public static string? ChildValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, localName, StringComparison.Ordinal))?.Value;

    public static string? DescendantValue(XElement parent, string localName) =>
        ByLocalName(parent, localName).Select(e => e.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>Reads a SOAP fault or ARCA <c>Errors</c> block, if present.</summary>
    public static ArcaSoapError? TryReadError(XDocument document)
    {
        var fault = ByLocalName(document, "Fault").FirstOrDefault();
        if (fault is not null)
        {
            return new ArcaSoapError(
                DescendantValue(fault, "faultcode") ?? DescendantValue(fault, "ErrorCode"),
                DescendantValue(fault, "faultstring") ?? DescendantValue(fault, "Reason") ?? DescendantValue(fault, "Message"));
        }

        var error = ByLocalName(document, "Err").FirstOrDefault();
        return error is null
            ? null
            : new ArcaSoapError(ChildValue(error, "Code"), ChildValue(error, "Msg"));
    }

    /// <summary>True when WSAA reports the already-existing-ticket condition (code 601 or message).</summary>
    public static bool IsAlreadyHasTicket(ArcaSoapError error) =>
        string.Equals(error.Code?.Trim(), "601", StringComparison.Ordinal)
        || (error.Message?.Contains("ya posee un ta", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Sanitizes a remote error detail for a log/exception message: single line, capped, and
    /// Token/Sign/password-like pairs redacted. The raw body is never used here.
    /// </summary>
    public static string SanitizeDetail(string? value, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "no detail";
        var collapsed = Whitespace.Replace(value, " ").Trim();
        var redacted = SecretPair.Replace(collapsed, "$1=[redacted]");
        return redacted.Length <= maxLength ? redacted : string.Concat(redacted.AsSpan(0, maxLength), "…");
    }

    /// <summary>Formats an ARCA error for a message without ever echoing the body.</summary>
    public static string DescribeError(string operation, ArcaSoapError error) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{operation}: ARCA returned an error (code {SanitizeDetail(error.Code, 40)}: {SanitizeDetail(error.Message)}).");
}
