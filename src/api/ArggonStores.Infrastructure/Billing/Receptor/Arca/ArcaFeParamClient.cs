using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>
/// One <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> row. The ID and class come from ARCA,
/// never fabricated. <see cref="CmpClase"/> is null when the response omits it.
/// </summary>
public sealed record ArcaCondicionIvaReceptorRow(int Id, string Description, string? CmpClase);

/// <summary>Reads the live receptor-condition parameter table from WSFEv1.</summary>
public interface IArcaFeParamClient
{
    Task<IReadOnlyList<ArcaCondicionIvaReceptorRow>> GetCondicionIvaReceptorAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Minimal WSFEv1 <c>FEParamGetCondicionIvaReceptor</c> client for <c>ClaseCmp="C"</c>. Sends
/// <c>Auth</c> Token/Sign/Cuit, parses the response namespace-tolerantly (local names only), is
/// XXE-safe through <see cref="ArcaSoap"/>, and never logs the request or response body.
/// </summary>
public sealed class ArcaFeParamClient : IArcaFeParamClient
{
    private const string FeNamespace = "http://ar.gov.afip.dif.FEV1/";
    private const string ClaseCmp = "C";
    private const string Operation = "FEParamGetCondicionIvaReceptor";
    private const string SoapAction = FeNamespace + Operation;

    private readonly ArcaSoapHttpClient _http;
    private readonly IArcaTicketProvider _tickets;
    private readonly IOptionsMonitor<ArcaReceptorOptions> _options;
    private readonly ILogger<ArcaFeParamClient> _logger;

    public ArcaFeParamClient(
        ArcaSoapHttpClient http,
        IArcaTicketProvider tickets,
        IOptionsMonitor<ArcaReceptorOptions> options,
        ILogger<ArcaFeParamClient> logger)
    {
        _http = http;
        _tickets = tickets;
        _options = options;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ArcaCondicionIvaReceptorRow>> GetCondicionIvaReceptorAsync(
        CancellationToken cancellationToken = default)
    {
        var options = _options.CurrentValue;
        var cuit = ArcaReceptorOptions.NormalizeCuit(options.Cuit);
        if (cuit.Length != 11)
            throw new ArcaConfigurationException("Billing:Receptor:Arca:Cuit must have 11 digits.");

        var ticket = await _tickets.GetTicketAsync(cancellationToken).ConfigureAwait(false);

        var endpoint = Uri.TryCreate(options.EffectiveFeParamEndpoint, UriKind.Absolute, out var uri)
            ? uri
            : throw new ArcaConfigurationException("Billing:Receptor:Arca FEParam endpoint is not an absolute URL.");

        var body = await _http.PostAsync(
                endpoint,
                soapAction: SoapAction,
                BuildEnvelope(ticket, cuit),
                Operation,
                cancellationToken)
            .ConfigureAwait(false);

        var rows = Parse(body);
        _logger.LogInformation(
            "ARCA {Operation} (ClaseCmp={ClaseCmp}) returned {RowCount} row(s)",
            Operation,
            ClaseCmp,
            rows.Count);
        return rows;
    }

    private static string BuildEnvelope(ArcaAccessTicket ticket, string cuit) =>
        string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:ar=\"",
            FeNamespace,
            "\"><soapenv:Header/><soapenv:Body><ar:",
            Operation,
            "><ar:Auth><ar:Token>",
            System.Security.SecurityElement.Escape(ticket.Token) ?? string.Empty,
            "</ar:Token><ar:Sign>",
            System.Security.SecurityElement.Escape(ticket.Sign) ?? string.Empty,
            "</ar:Sign><ar:Cuit>",
            cuit,
            "</ar:Cuit></ar:Auth><ar:ClaseCmp>",
            ClaseCmp,
            "</ar:ClaseCmp></ar:",
            Operation,
            "></soapenv:Body></soapenv:Envelope>");

    private static IReadOnlyList<ArcaCondicionIvaReceptorRow> Parse(string body)
    {
        var document = ArcaSoap.Parse(body, Operation);
        var error = ArcaSoap.TryReadError(document);
        if (error is not null)
            throw new ArcaServiceException(ArcaSoap.DescribeError(Operation, error));

        var result = ArcaSoap.ByLocalName(document, "FEParamGetCondicionIvaReceptorResult").FirstOrDefault()
            ?? throw new ArcaServiceException($"{Operation}: response has no result element.");

        var rows = new List<ArcaCondicionIvaReceptorRow>();
        foreach (var element in ArcaSoap.ByLocalName(result, "CondicionIvaReceptor"))
        {
            var idText = ArcaSoap.ChildValue(element, "Id");
            var description = ArcaSoap.ChildValue(element, "Desc");
            if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || id <= 0)
                continue; // malformed row: drop, never fabricate an ID
            if (string.IsNullOrWhiteSpace(description))
                continue;
            var cmpClase = ArcaSoap.ChildValue(element, "Cmp_Clase");
            rows.Add(new ArcaCondicionIvaReceptorRow(
                id,
                description.Trim(),
                string.IsNullOrWhiteSpace(cmpClase) ? null : cmpClase.Trim()));
        }

        return rows;
    }
}
