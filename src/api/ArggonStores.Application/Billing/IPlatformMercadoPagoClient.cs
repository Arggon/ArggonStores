namespace ArggonStores.Application.Billing;

/// <summary>
/// Platform Mercado Pago port for seller subscription preapprovals (#973 Slice 3a / Slice 5).
/// Authenticated with the platform credential only — never per-store OAuth credentials.
/// Application.Billing must not reference shopper payment ports (architecture test).
/// </summary>
public interface IPlatformMercadoPagoClient
{
    Task<PlatformPreapprovalCreateResult> CreatePreapprovalAsync(
        PlatformPreapprovalCreateRequest request,
        CancellationToken cancellationToken = default);

    Task<PlatformPreapprovalSnapshot?> GetPreapprovalAsync(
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
        CancellationToken cancellationToken = default);
}
