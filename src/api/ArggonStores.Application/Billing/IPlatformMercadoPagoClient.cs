namespace ArggonStores.Application.Billing;






public interface IPlatformMercadoPagoClient
{
    Task<PlatformPreapprovalCreateResult> CreatePreapprovalAsync(
        PlatformPreapprovalCreateRequest request,
        CancellationToken cancellationToken = default);





    Task<PlatformPreapprovalGetResult> GetPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default);

    Task<PlatformPaymentSnapshot?> GetAuthorizedPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken = default);






    Task<PlatformPreapprovalSnapshot> UpdatePreapprovalAmountAsync(
        string preapprovalId,
        decimal amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default);




    Task<PlatformPreapprovalSnapshot> CancelPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default);






    Task<PlatformRefundResult> RefundPaymentAsync(
        string providerPaymentId,
        decimal? amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

}
