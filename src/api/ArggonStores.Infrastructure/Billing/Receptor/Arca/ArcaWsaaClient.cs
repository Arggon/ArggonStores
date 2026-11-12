using System.Globalization;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>A ticket returned by WSAA <c>loginCms</c>. Token/Sign are credentials: never log them.</summary>
public sealed record ArcaLoginTicket(string Token, string Sign, DateTimeOffset ExpirationTime);

/// <summary>
/// Minimal WSAA <c>loginCms</c> SOAP client (homologación default). The request carries a CMS over
/// the TRA; the response carries Token/Sign. Neither the body nor the credentials are logged.
/// </summary>
public sealed class ArcaWsaaClient
{
    private const string SoapNamespace = "http://wsaa.view.sua.dvadac.desein.afip.gov";
    private const string Operation = "WSAA loginCms";

    private readonly ArcaSoapHttpClient _http;
    private readonly IOptionsMonitor<ArcaReceptorOptions> _options;
    private readonly ILogger<ArcaWsaaClient> _logger;

    public ArcaWsaaClient(
        ArcaSoapHttpClient http,
        IOptionsMonitor<ArcaReceptorOptions> options,
        ILogger<ArcaWsaaClient> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public async Task<ArcaLoginTicket> LoginAsync(
        string signedTraBase64,
        CancellationToken cancellationToken = default)
    {
        var endpoint = BuildEndpoint(_options.CurrentValue.EffectiveLoginEndpoint);
        var envelope = BuildEnvelope(signedTraBase64);

        string body;
        try
        {
            body = await _http.PostAsync(endpoint, soapAction: "\"\"", envelope, Operation, cancellationToken);
        }
        catch (ArcaFaultException fault)
        {
            // WSAA sends faults (including "ya posee un TA válido") with HTTP 500. Detect the
            // existing-ticket condition from the sanitized fault so the provider can reuse a cache.
            if (ArcaSoap.IsAlreadyHasTicket(new ArcaSoapError(fault.FaultCode, fault.FaultDetail)))
                throw new ArcaTicketAlreadyValidException(
                    "WSAA reports that a valid access ticket already exists.",
                    fault);
            throw;
        }

        var document = ArcaSoap.Parse(body, Operation);
        var error = ArcaSoap.TryReadError(document);
        if (error is not null)
        {
            if (ArcaSoap.IsAlreadyHasTicket(error))
                throw new ArcaTicketAlreadyValidException("WSAA reports that a valid access ticket already exists.");
            throw new ArcaServiceException(ArcaSoap.DescribeError(Operation, error));
        }

        var loginCmsReturn = ArcaSoap.ByLocalName(document, "loginCmsReturn").FirstOrDefault();
        if (loginCmsReturn is null || string.IsNullOrWhiteSpace(loginCmsReturn.Value))
            throw new ArcaServiceException($"{Operation}: response has no loginCmsReturn payload.");

        // WSAA returns the login ticket response XML escaped inside loginCmsReturn.
        var ticketDocument = ArcaSoap.Parse(loginCmsReturn.Value.Trim(), "WSAA loginTicketResponse");
        var ticketError = ArcaSoap.TryReadError(ticketDocument);
        if (ticketError is not null)
            throw new ArcaServiceException(ArcaSoap.DescribeError("WSAA loginTicketResponse", ticketError));

        var token = ArcaSoap.ByLocalName(ticketDocument, "token").FirstOrDefault()?.Value?.Trim();
        var sign = ArcaSoap.ByLocalName(ticketDocument, "sign").FirstOrDefault()?.Value?.Trim();
        var expirationText = ArcaSoap.ByLocalName(ticketDocument, "expirationTime").FirstOrDefault()?.Value;

        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(sign))
            throw new ArcaServiceException("WSAA loginTicketResponse is missing token/sign.");
        if (!DateTimeOffset.TryParse(
                expirationText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var expiration))
        {
            throw new ArcaServiceException("WSAA loginTicketResponse has an unparseable expirationTime.");
        }

        _logger.LogInformation("WSAA loginCms succeeded; access ticket expires {ExpiresAt:u}", expiration);
        return new ArcaLoginTicket(token, sign, expiration);
    }

    private static Uri BuildEndpoint(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            ? uri
            : throw new ArcaConfigurationException("Billing:Receptor:Arca login endpoint is not an absolute URL.");

    private static string BuildEnvelope(string signedTraBase64) =>
        string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:wsaa=\"",
            SoapNamespace,
            "\"><soapenv:Header/><soapenv:Body><wsaa:loginCms><wsaa:in0>",
            SecurityElement.Escape(signedTraBase64) ?? string.Empty,
            "</wsaa:in0></wsaa:loginCms></soapenv:Body></soapenv:Envelope>");
}
