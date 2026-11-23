using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;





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





public sealed class ArcaTicketAlreadyValidException : ArcaServiceException
{
    public ArcaTicketAlreadyValidException(string message)
        : base(message)
    {
    }

    public ArcaTicketAlreadyValidException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}







public sealed class ArcaFaultException : ArcaServiceException
{
    public ArcaFaultException(string operation, int statusCode, string? faultCode, string faultDetail)
        : base(BuildMessage(operation, statusCode, faultCode, faultDetail))
    {
        StatusCode = statusCode;
        FaultCode = faultCode;
        FaultDetail = faultDetail;
    }

    public int StatusCode { get; }

    public string? FaultCode { get; }

    public string FaultDetail { get; }

    private static string BuildMessage(string operation, int statusCode, string? faultCode, string faultDetail) =>
        faultCode is null
            ? $"{operation}: ARCA fault {statusCode}: {faultDetail}"
            : $"{operation}: ARCA fault {statusCode}: {faultDetail} (code {faultCode})";
}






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

            throw new ArcaServiceException($"{operation}: ARCA request timed out.");
        }
        catch (HttpRequestException ex)
        {
            throw new ArcaServiceException($"{operation}: ARCA transport failure.", ex);
        }

        using (response)
        {
            var body = await ReadBoundedBodyAsync(response.Content, operation, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw NonSuccessResponse(operation, response.StatusCode, body);
            return body;
        }
    }






    private static async Task<string> ReadBoundedBodyAsync(
        HttpContent content,
        string operation,
        CancellationToken cancellationToken)
    {
        const int maxBytes = ArcaXmlSanitizer.MaxUtf8Bytes;

        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        var total = 0;
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
                throw new ArcaServiceException($"{operation}: ARCA response exceeded the 1 MiB size limit.");
            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }






    private static ArcaServiceException NonSuccessResponse(
        string operation,
        HttpStatusCode statusCode,
        string body)
    {
        var fault = TryReadFault(body);
        if (fault is not null)
        {
            var code = string.IsNullOrWhiteSpace(fault.Code) ? null : ArcaSoap.SanitizeDetail(fault.Code, 40);
            var detail = ArcaSoap.SanitizeDetail(fault.Message, 300);
            return new ArcaFaultException(operation, (int)statusCode, code, detail);
        }

        return new ArcaServiceException(
            $"{operation}: ARCA returned HTTP {(int)statusCode} ({statusCode}).");
    }

    private static ArcaSoapError? TryReadFault(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;
        try
        {
            var document = ArcaSoap.Parse(body, "ARCA error response");
            return ArcaSoap.TryReadError(document);
        }
        catch (ArcaServiceException)
        {

            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}


internal sealed record ArcaSoapError(string? Code, string? Message);






internal static partial class ArcaSoap
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SecretPair = new(
        @"(?i)\b(token|sign|password|certificatep12|p12)\b\s*[:=]?\s*\S+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);


    private static readonly Regex CuitLike = new(
        @"\b\d{11}\b",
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

            throw new ArcaServiceException($"{operation}: ARCA returned malformed or unsafe XML.", ex);
        }
    }

    public static IEnumerable<XElement> ByLocalName(XContainer root, string localName) =>
        root.Descendants().Where(e => string.Equals(e.Name.LocalName, localName, StringComparison.Ordinal));

    public static string? ChildValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, localName, StringComparison.Ordinal))?.Value;

    public static string? DescendantValue(XElement parent, string localName) =>
        ByLocalName(parent, localName).Select(e => e.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));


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


    public static bool IsAlreadyHasTicket(ArcaSoapError error) =>
        string.Equals(error.Code?.Trim(), "601", StringComparison.Ordinal)
        || (error.Message?.Contains("ya posee un ta", StringComparison.OrdinalIgnoreCase) ?? false);





    public static string SanitizeDetail(string? value, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "no detail";
        var collapsed = Whitespace.Replace(value, " ").Trim();
        var redacted = SecretPair.Replace(collapsed, "$1=[redacted]");
        redacted = CuitLike.Replace(redacted, "[redacted-cuit]");
        return redacted.Length <= maxLength ? redacted : string.Concat(redacted.AsSpan(0, maxLength), "…");
    }


    public static string DescribeError(string operation, ArcaSoapError error) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{operation}: ARCA returned an error (code {SanitizeDetail(error.Code, 40)}: {SanitizeDetail(error.Message)}).");
}
