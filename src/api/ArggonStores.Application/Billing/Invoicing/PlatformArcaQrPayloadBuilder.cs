using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Inputs for RG 4892 fiscal QR JSON v1 (design-974 §6).</summary>
public sealed record PlatformArcaQrPayload(
    DateOnly Fecha,
    string IssuerCuit,
    int PtoVta,
    int TipoCmp,
    long NroCmp,
    decimal Importe,
    string Moneda,
    decimal Ctz,
    int? TipoDocRec,
    long? NroDocRec,
    string TipoCodAut,
    string CodAut);

public sealed record PlatformArcaQrBuildResult(string QrJson, string QrUrl, string Base64Payload);

/// <summary>
/// Pure RG 4892 QR builder for platform subscription invoices.
/// Default host <c>https://www.arca.gob.ar/fe/qr/</c>; no network I/O.
/// </summary>
public static class PlatformArcaQrPayloadBuilder
{
    public const string DefaultQrBaseUrl = "https://www.arca.gob.ar/fe/qr/";
    public const int SchemaVersion = 1;
    public const string TipoCodAutCae = "E";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = null,
    };

    public static PlatformArcaQrBuildResult Build(
        PlatformArcaQrPayload payload,
        string? qrBaseUrl = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (!Cuit.IsValid(payload.IssuerCuit))
            throw new ArgumentException("Issuer CUIT is invalid.", nameof(payload));
        if (payload.PtoVta <= 0)
            throw new ArgumentOutOfRangeException(nameof(payload), "ptoVta must be positive.");
        if (payload.TipoCmp <= 0)
            throw new ArgumentOutOfRangeException(nameof(payload), "tipoCmp must be positive.");
        if (payload.NroCmp <= 0)
            throw new ArgumentOutOfRangeException(nameof(payload), "nroCmp must be positive.");
        PlatformFacturaCMoney.EnsureArsAmount(payload.Importe, nameof(payload.Importe));
        if (string.IsNullOrWhiteSpace(payload.Moneda))
            throw new ArgumentException("moneda is required.", nameof(payload));
        if (payload.Ctz <= 0m)
            throw new ArgumentOutOfRangeException(nameof(payload), "ctz must be positive.");
        if (string.IsNullOrWhiteSpace(payload.TipoCodAut))
            throw new ArgumentException("tipoCodAut is required.", nameof(payload));
        if (string.IsNullOrWhiteSpace(payload.CodAut) || payload.CodAut.Length != 14 || !payload.CodAut.All(char.IsAsciiDigit))
            throw new ArgumentException("codAut must be a 14-digit CAE.", nameof(payload));
        if (payload.TipoDocRec is not null && payload.NroDocRec is null)
            throw new ArgumentException("nroDocRec is required when tipoDocRec is set.", nameof(payload));
        if (payload.TipoDocRec is null && payload.NroDocRec is not null)
            throw new ArgumentException("tipoDocRec is required when nroDocRec is set.", nameof(payload));

        var cuit = Cuit.Normalize(payload.IssuerCuit);
        var dto = new QrJsonDto
        {
            ver = SchemaVersion,
            fecha = payload.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            cuit = long.Parse(cuit, CultureInfo.InvariantCulture),
            ptoVta = payload.PtoVta,
            tipoCmp = payload.TipoCmp,
            nroCmp = payload.NroCmp,
            importe = payload.Importe,
            moneda = payload.Moneda,
            ctz = payload.Ctz,
            tipoDocRec = payload.TipoDocRec,
            nroDocRec = payload.NroDocRec,
            tipoCodAut = payload.TipoCodAut,
            codAut = long.Parse(payload.CodAut, CultureInfo.InvariantCulture),
        };

        var qrJson = JsonSerializer.Serialize(dto, JsonOptions);
        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(qrJson));
        var baseUrl = string.IsNullOrWhiteSpace(qrBaseUrl) ? DefaultQrBaseUrl : qrBaseUrl.Trim();
        // Spec: {URL}?p={base64(JSON)} — URL may already end with '/'.
        var qrUrl = baseUrl.Contains('?', StringComparison.Ordinal)
            ? throw new ArgumentException("qrBaseUrl must not include a query string.", nameof(qrBaseUrl))
            : $"{baseUrl.TrimEnd('/')}/?p={base64}";

        return new PlatformArcaQrBuildResult(qrJson, qrUrl, base64);
    }

    public static QrJsonDto Parse(string qrJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(qrJson);
        return JsonSerializer.Deserialize<QrJsonDto>(qrJson, JsonOptions)
               ?? throw new InvalidOperationException("QR JSON deserialized to null.");
    }

    public sealed class QrJsonDto
    {
        public int ver { get; set; }
        public string fecha { get; set; } = "";
        public long cuit { get; set; }
        public int ptoVta { get; set; }
        public int tipoCmp { get; set; }
        public long nroCmp { get; set; }
        public decimal importe { get; set; }
        public string moneda { get; set; } = "";
        public decimal ctz { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? tipoDocRec { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? nroDocRec { get; set; }
        public string tipoCodAut { get; set; } = "";
        public long codAut { get; set; }
    }
}
