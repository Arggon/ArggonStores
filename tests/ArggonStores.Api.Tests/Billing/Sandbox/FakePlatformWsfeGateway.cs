using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// In-process homologación fake for <see cref="IPlatformSubscriptionInvoicingGateway"/> (#974).
/// Never calls the network. Scripts authorize / reject / timeout→consult / number conflicts.
/// </summary>
public sealed class FakePlatformWsfeGateway : IPlatformSubscriptionInvoicingGateway
{
    private readonly object _gate = new();
    private readonly Dictionary<(string Cuit, int PtoVta, int CbteTipo), long> _lastAuthorized = new();
    private readonly Dictionary<(string Cuit, int PtoVta, int CbteTipo, long Nro), AuthorizedRow> _authorized = new();
    private readonly HashSet<(string Cuit, int PtoVta, int CbteTipo, long Nro)> _reserved = new();
    private PlatformCaeOutcome _nextOutcome = PlatformCaeOutcome.Authorized;
    private string? _nextObservations;
    private int _caeSeq;

    public int RequestCaeCalls { get; private set; }
    public int ConsultCalls { get; private set; }
    public int GetLastAuthorizedCalls { get; private set; }

    public void ScriptNextOutcome(PlatformCaeOutcome outcome, string? observations = null)
    {
        lock (_gate)
        {
            _nextOutcome = outcome;
            _nextObservations = observations;
        }
    }

    public void SeedLastAuthorized(string issuerCuit, int ptoVta, int cbteTipo, long lastNro)
    {
        lock (_gate)
        {
            _lastAuthorized[(NormalizeCuit(issuerCuit), ptoVta, cbteTipo)] = lastNro;
        }
    }

    /// <summary>
    /// Simulates "timeout after ARCA accepted": next Request returns Unknown, but Consult finds Authorized.
    /// </summary>
    public void ScriptTimeoutThenConsultAdopts(string cae = "12345678901234", DateOnly? caeVto = null)
    {
        lock (_gate)
        {
            _nextOutcome = PlatformCaeOutcome.Unknown;
            _nextObservations = "timeout";
            _pendingAdopt = new PendingAdopt(cae, caeVto ?? DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(10)));
        }
    }

    private PendingAdopt? _pendingAdopt;

    private sealed record PendingAdopt(string Cae, DateOnly CaeFchVto);
    private sealed record AuthorizedRow(string Cae, DateOnly CaeFchVto, string? ResultCode, string? Observations);

    public Task<long> GetLastAuthorizedNumberAsync(
        string issuerCuit, int ptoVta, int cbteTipo, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            GetLastAuthorizedCalls++;
            var key = (NormalizeCuit(issuerCuit), ptoVta, cbteTipo);
            return Task.FromResult(_lastAuthorized.TryGetValue(key, out var n) ? n : 0L);
        }
    }

    public Task<PlatformCaeRequestResult> RequestCaeAsync(
        PlatformCaeRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        PlatformFacturaCMoney.EnsureArsAmount(request.ImpTotal);
        if (!string.Equals(request.Currency, PlatformFacturaCMoney.ArsCurrencyCode, StringComparison.Ordinal)
            && !string.Equals(request.Currency, PlatformFacturaCMoney.PesMonId, StringComparison.Ordinal))
        {
            throw new ArgumentException("Sandbox platform invoicing only accepts ARS/PES.", nameof(request));
        }

        lock (_gate)
        {
            RequestCaeCalls++;
            var cuit = NormalizeCuit(request.IssuerCuit);
            var key = (cuit, request.PtoVta, request.CbteTipo, request.CbteNro);

            if (_authorized.ContainsKey(key) || _reserved.Contains(key))
            {
                return Task.FromResult(new PlatformCaeRequestResult(
                    PlatformCaeOutcome.Rejected,
                    Cae: null,
                    CaeFchVto: null,
                    ResultCode: "DUPLICATE_NUMBER",
                    Observations: "Comprobante number already used."));
            }

            var outcome = _nextOutcome;
            var observations = _nextObservations;
            // Reset scripted outcome to Authorized after one use (except Unknown+adopt keeps adopt).
            _nextOutcome = PlatformCaeOutcome.Authorized;
            _nextObservations = null;

            if (outcome == PlatformCaeOutcome.Rejected)
            {
                // R does not consume the ARCA sequence — do not bump lastAuthorized / do not reserve.
                return Task.FromResult(new PlatformCaeRequestResult(
                    PlatformCaeOutcome.Rejected,
                    Cae: null,
                    CaeFchVto: null,
                    ResultCode: "R",
                    Observations: observations ?? "Rejected"));
            }

            if (outcome == PlatformCaeOutcome.Unknown)
            {
                _reserved.Add(key);
                if (_pendingAdopt is { } adopt)
                {
                    _authorized[key] = new AuthorizedRow(adopt.Cae, adopt.CaeFchVto, "A", "adopt-on-consult");
                    var lastKey = (cuit, request.PtoVta, request.CbteTipo);
                    _lastAuthorized[lastKey] = Math.Max(
                        _lastAuthorized.GetValueOrDefault(lastKey), request.CbteNro);
                    _pendingAdopt = null;
                }

                return Task.FromResult(new PlatformCaeRequestResult(
                    PlatformCaeOutcome.Unknown,
                    Cae: null,
                    CaeFchVto: null,
                    ResultCode: "UNKNOWN",
                    Observations: observations ?? "timeout"));
            }

            var cae = NextCae();
            var vto = request.CbteFch.AddDays(10);
            _authorized[key] = new AuthorizedRow(cae, vto, "A", null);
            _lastAuthorized[(cuit, request.PtoVta, request.CbteTipo)] = request.CbteNro;
            return Task.FromResult(new PlatformCaeRequestResult(
                PlatformCaeOutcome.Authorized,
                Cae: cae,
                CaeFchVto: vto,
                ResultCode: "A",
                Observations: null,
                RequestXml: BuildStubRequestXml(request),
                ResponseXml: BuildStubResponseXml(request, cae, vto)));
        }
    }

    public Task<PlatformComprobanteConsultResult?> ConsultComprobanteAsync(
        string issuerCuit, int ptoVta, int cbteTipo, long cbteNro, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            ConsultCalls++;
            var key = (NormalizeCuit(issuerCuit), ptoVta, cbteTipo, cbteNro);
            if (!_authorized.TryGetValue(key, out var row))
                return Task.FromResult<PlatformComprobanteConsultResult?>(null);

            return Task.FromResult<PlatformComprobanteConsultResult?>(new PlatformComprobanteConsultResult(
                PtoVta: ptoVta,
                CbteTipo: cbteTipo,
                CbteNro: cbteNro,
                IsAuthorized: true,
                Cae: row.Cae,
                CaeFchVto: row.CaeFchVto,
                ResultCode: row.ResultCode,
                Observations: row.Observations));
        }
    }

    private string NextCae()
    {
        _caeSeq++;
        // 14 digits, deterministic for tests.
        return (_caeSeq + 10000000000000L).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }


    private static string BuildStubRequestXml(PlatformCaeRequest request) =>
        $"<FECAESolicitar><CbteTipo>{request.CbteTipo}</CbteTipo><PtoVta>{request.PtoVta}</PtoVta>"
        + $"<CbteNro>{request.CbteNro}</CbteNro>"
        + $"<ImpTotal>{request.ImpTotal.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}</ImpTotal>"
        + $"<DocNro>{request.ReceiverDocNro}</DocNro></FECAESolicitar>";

    private static string BuildStubResponseXml(PlatformCaeRequest request, string cae, DateOnly vto) =>
        $"<FECAEResponse><Resultado>A</Resultado><CAE>{cae}</CAE><CAEFchVto>{vto:yyyy-MM-dd}</CAEFchVto>"
        + $"<CbteTipo>{request.CbteTipo}</CbteTipo><PtoVta>{request.PtoVta}</PtoVta>"
        + $"<CbteNro>{request.CbteNro}</CbteNro><DocNro>{request.ReceiverDocNro}</DocNro>"
        + $"<ImpTotal>{request.ImpTotal.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}</ImpTotal>"
        + "</FECAEResponse>";

    private static string NormalizeCuit(string cuit)
    {
        if (!Cuit.IsValid(cuit))
            throw new ArgumentException("Issuer CUIT is invalid.", nameof(cuit));
        return Cuit.Normalize(cuit);
    }
}
