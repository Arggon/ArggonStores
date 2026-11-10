namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Outbox over <c>SubscriptionInvoiceHook</c>: claim Pending rows and mark Issued/Failed/NeedsReceptor.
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

    /// <summary>
    /// Cross-tenant sweep (requires <c>RunAsPlatform</c>): Pending hooks older than
    /// <paramref name="sla"/> that are stuck — held claim lease (<c>UpdatedAt &gt; now</c>)
    /// or a live invoice in Requesting/Unknown (not claimable for auto-issue).
    /// Caps at 200 rows ordered by <c>CreatedAt</c>.
    /// </summary>
    Task<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>> ListPendingSlaBreachesAsync(
        TimeSpan sla,
        CancellationToken cancellationToken = default);
}
