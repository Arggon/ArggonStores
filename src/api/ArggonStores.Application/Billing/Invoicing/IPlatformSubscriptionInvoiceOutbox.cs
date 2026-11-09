namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Outbox over <c>SubscriptionInvoiceHook</c>: claim Pending rows and mark Issued/Failed.
/// Billing never blocks store access on invoice latency (ADR-0012 §8).
/// </summary>
public interface IPlatformSubscriptionInvoiceOutbox
{
    /// <summary>
    /// Claims up to <paramref name="maxCount"/> Pending hooks (DB implementations use
    /// <c>FOR UPDATE SKIP LOCKED</c> or equivalent). The lease is sized to the batch so a
    /// sequential slow-gateway sweep cannot expire before the tail runs.
    /// </summary>
    Task<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>> ClaimPendingAsync(
        int maxCount,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extends the claim lease on a still-Pending hook while the worker is mid-batch.
    /// No-op when the hook is already terminal.
    /// </summary>
    Task RenewLeaseAsync(Guid hookId, CancellationToken cancellationToken = default);

    Task MarkIssuedAsync(
        Guid hookId,
        Guid fiscalDocumentId,
        CancellationToken cancellationToken = default);

    Task MarkFailedAsync(
        Guid hookId,
        string errorCode,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ops requeue: Failed → Pending for terminal fail-closed codes
    /// (<c>ISSUER_NOT_CONFIGURED</c> / <c>RECEIVER_CUIT_MISSING</c> / <c>CHARGE_NOT_FOUND</c>)
    /// after config/data is fixed. Returns false when the hook is missing, not Failed, or
    /// the error code is not requeueable.
    /// </summary>
    Task<bool> RequeueFailedAsync(Guid hookId, CancellationToken cancellationToken = default);
}
