namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Factura C / NC C CAE request. Amounts are ARS <c>decimal(18,2)</c> from the charge/hook only —
/// never client-supplied (design-974 §5.1 / threat P5).
/// </summary>
public sealed record PlatformCaeRequest(
    string IssuerCuit,
    int PtoVta,
    int CbteTipo,
    long CbteNro,
    DateOnly CbteFch,
    decimal ImpTotal,
    string Currency,
    int Concepto,
    DateOnly? FchServDesde,
    DateOnly? FchServHasta,
    DateOnly? FchVtoPago,
    int? ReceiverDocTipo,
    long? ReceiverDocNro,
    PlatformAssociatedComprobante? AssociatedOriginal,
    // ARCA manual v4.8 CondicionIVAReceptorId (RG 5616): mandatory from 01/12/2026 (error 10246).
    // Resolved from FEParamGetCondicionIvaReceptor(ClaseCmp="C") / the contador-signed seed.
    // Security: nullable only for legacy call sites. Any future CAE path must fail closed when
    // this is null, and any adapter that serializes the receptor Name must XML-escape it.
    int? CondicionIvaReceptorId);

/// <summary>Associated original comprobante for a nota de crédito (RG 4540 <c>CbtesAsoc</c>).</summary>
public sealed record PlatformAssociatedComprobante(int Tipo, int PtoVta, long Nro);

public sealed record PlatformCaeRequestResult(
    PlatformCaeOutcome Outcome,
    string? Cae,
    DateOnly? CaeFchVto,
    string? ResultCode,
    string? Observations,
    /// <summary>Sanitized FECAESolicitar request XML for the fiscal archive (Legal MUST). Fake OK.</summary>
    string? RequestXml = null,
    /// <summary>Sanitized FECAESolicitar response XML for the fiscal archive (Legal MUST). Fake OK.</summary>
    string? ResponseXml = null);

public sealed record PlatformComprobanteConsultResult(
    int PtoVta,
    int CbteTipo,
    long CbteNro,
    bool IsAuthorized,
    string? Cae,
    DateOnly? CaeFchVto,
    string? ResultCode,
    string? Observations);
