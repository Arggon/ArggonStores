namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Outbox over <c>SubscriptionInvoiceHook</c>: claim Pending rows and mark Issued/Failed/NeedsReceptor.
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
    /// Extends the claim lease on a still-Pending hook immediately before the window gate
    /// and <c>ProcessAsync</c>. Single conditional UPDATE: Status=Pending AND UpdatedAt &gt; now
    /// (lease still live) AND UpdatedAt = heldLeaseUntilUtc (still the lease this worker
    /// claimed). Never shortens: the written lease is <c>max(held, now + configured lease)</c>.
    /// Returns the new <c>leaseUntil</c>, or <see langword="null"/> when 0 rows change —
    /// caller must abort (no process / MarkIssued / MarkFailed / MarkNeedsReceptor).
    /// </summary>
    Task<DateTime?> RenewLeaseAsync(
        Guid hookId,
        DateTime heldLeaseUntilUtc,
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
    /// Pending → NeedsReceptor compare-and-swap (Id + StoreId + Status=Pending + the
    /// renewed lease on <c>UpdatedAt</c>). Returns <see langword="false"/> when 0 rows
    /// match (already Issued/Failed/NeedsReceptor, or re-leased by another worker) —
    /// the existing status is left unchanged. Used for a missing receptor profile and
    /// for a pre-CAE CbteFch-window / 10016 park.
    /// </summary>
    Task<bool> MarkNeedsReceptorAsync(
        Guid hookId,
        Guid storeId,
        string errorCode,
        DateTime renewedLeaseUntilUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cross-tenant sweep (requires <c>RunAsPlatform</c>): Pending hooks older than
    /// <paramref name="sla"/> as of <paramref name="utcNow"/> that are stuck — held
    /// claim lease (<c>UpdatedAt &gt; utcNow</c>) or a live invoice in Requesting/Unknown
    /// (not claimable for auto-issue). Caps at
    /// <see cref="SlaBreachLimit"/> rows ordered by <c>CreatedAt</c>.
    /// </summary>
    Task<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>> ListPendingSlaBreachesAsync(
        TimeSpan sla,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>Cap on <see cref="ListPendingSlaBreachesAsync"/> (also the truncation log threshold).</summary>
    public const int SlaBreachLimit = 200;
}
