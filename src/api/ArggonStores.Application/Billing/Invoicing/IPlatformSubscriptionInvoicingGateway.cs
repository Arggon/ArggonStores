namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Platform SaaS CAE gateway (automated RECE path only). Manual Comprobantes-en-línea bypasses this.
/// Must not use merchant fiscal ports or store-delegated tickets (ADR-0012).
/// </summary>
public interface IPlatformSubscriptionInvoicingGateway
{
    Task<long> GetLastAuthorizedNumberAsync(
        string issuerCuit,
        int ptoVta,
        int cbteTipo,
        CancellationToken cancellationToken = default);

    Task<PlatformCaeRequestResult> RequestCaeAsync(
        PlatformCaeRequest request,
        CancellationToken cancellationToken = default);

    Task<PlatformComprobanteConsultResult?> ConsultComprobanteAsync(
        string issuerCuit,
        int ptoVta,
        int cbteTipo,
        long cbteNro,
        CancellationToken cancellationToken = default);
}
