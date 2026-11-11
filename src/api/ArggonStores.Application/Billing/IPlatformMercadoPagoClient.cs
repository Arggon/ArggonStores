namespace ArggonStores.Application.Billing;

/// <summary>
/// Platform Mercado Pago port for seller subscription preapprovals (#973 Slice 3a / Slice 5 / #745).
/// Authenticated with the platform credential only — never per-store OAuth credentials.
/// Application.Billing must not reference shopper payment ports (architecture test).
/// </summary>
public interface IPlatformMercadoPagoClient
{
    Task<PlatformPreapprovalCreateResult> CreatePreapprovalAsync(
        PlatformPreapprovalCreateRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// GET preapproval. Returns <see cref="PlatformPreapprovalGetResult.NotFound"/> only on
    /// explicit 404; empty/malformed Id is <see cref="PlatformPreapprovalGetResult.Invalid"/> (#1264).
    /// </summary>
    Task<PlatformPreapprovalGetResult> GetPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default);

    Task<PlatformPaymentSnapshot?> GetAuthorizedPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// PUT <c>/preapproval/{id}</c> setting <c>auto_recurring.transaction_amount</c> (ARS)
    /// from the server <see cref="Domain.Entities.SubscriptionPlan.AmountArs"/> only (#973 Slice 5).
    /// Never invent a client-side amount.
    /// </summary>
    Task<PlatformPreapprovalSnapshot> UpdatePreapprovalAmountAsync(
        string preapprovalId,
        decimal amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancel a platform preapproval (PUT status=cancelled). Idempotent when already cancelled (#745).
    /// </summary>
    Task<PlatformPreapprovalSnapshot> CancelPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// POST <c>/v1/payments/{id}/refunds</c> with a stable <c>X-Idempotency-Key</c> (#1210).
    /// <paramref name="providerPaymentId"/> is the ledger id (authorized_payment id); the client
    /// resolves the nested payment id when needed. Never invent a second key for the same charge.
    /// </summary>
    Task<PlatformRefundResult> RefundPaymentAsync(
        string providerPaymentId,
        decimal? amountArs,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

}
