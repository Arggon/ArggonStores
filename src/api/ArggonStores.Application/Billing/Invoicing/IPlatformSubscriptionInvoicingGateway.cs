namespace ArggonStores.Application.Billing.Invoicing;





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
