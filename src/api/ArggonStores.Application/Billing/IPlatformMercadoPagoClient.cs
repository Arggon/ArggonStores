namespace ArggonStores.Application.Billing;

/// <summary>
/// Platform Mercado Pago port for seller subscription preapprovals (#973 Slice 3a).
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
    /// Cancel a platform preapproval (PUT status=cancelled). Idempotent when already cancelled.
    /// </summary>
    Task<PlatformPreapprovalSnapshot> CancelPreapprovalAsync(
        string preapprovalId,
        CancellationToken cancellationToken = default);
}
