namespace ArggonStores.Application.Billing.Invoicing;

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
    int? CondicionIvaReceptorId);

public sealed record PlatformAssociatedComprobante(int Tipo, int PtoVta, long Nro);

public sealed record PlatformCaeRequestResult(
    PlatformCaeOutcome Outcome,
    string? Cae,
    DateOnly? CaeFchVto,
    string? ResultCode,
    string? Observations,

    string? RequestXml = null,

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
