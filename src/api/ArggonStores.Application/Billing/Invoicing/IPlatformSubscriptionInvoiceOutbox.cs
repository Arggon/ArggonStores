namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Outbox over <c>SubscriptionInvoiceHook</c>: claim Pending rows and mark Issued/Failed.
/// Billing never blocks store access on invoice latency (ADR-0012 §8).
/// </summary>
public interface IPlatformSubscriptionInvoiceOutbox
{
    /// <summary>
    /// Claims up to <paramref name="maxCount"/> Pending hooks (DB implementations use
    /// <c>FOR UPDATE SKIP LOCKED</c> or equivalent).
    /// </summary>
    Task<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>> ClaimPendingAsync(
        int maxCount,
        CancellationToken cancellationToken = default);

    Task MarkIssuedAsync(
        Guid hookId,
        Guid fiscalDocumentId,
        CancellationToken cancellationToken = default);

    Task MarkFailedAsync(
        Guid hookId,
        string errorCode,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Pending → NeedsReceptor (not claimable). Idempotent if the hook is already NeedsReceptor.
    /// Used for a missing receptor profile and for a pre-CAE CbteFch-window / 10016 park.
    /// </summary>
    Task MarkNeedsReceptorAsync(
        Guid hookId,
        string errorCode,
        CancellationToken cancellationToken = default);
}
