namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// Persistence port for the receptor billing profile (columns on <c>Stores</c>) and the
/// receptor re-queue of <c>SubscriptionInvoiceHooks</c>. Implemented in Infrastructure; every
/// method runs under the caller's tenant scope (request <c>RunAs(storeId)</c>).
/// </summary>
public interface IReceptorProfileRepository
{
    Task<ReceptorProfileSnapshot?> GetAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the profile only when the stored version still equals <paramref name="expectedVersion"/>
    /// (optimistic concurrency, atomic in the database). Returns the new version, or null on conflict.
    /// </summary>
    Task<int?> TrySaveAsync(
        Guid storeId,
        int expectedVersion,
        ReceptorProfileWrite write,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>True when ≥1 hook of the store is Failed with <c>RECEIVER_CUIT_MISSING</c> (not yet issued).</summary>
    Task<bool> HasPendingReceptorFailureAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>Failed <c>RECEIVER_CUIT_MISSING</c> hooks never touched by the receptor re-queue.</summary>
    Task<IReadOnlyList<ReceptorRequeueCandidate>> ListRequeueCandidatesAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Failed → Pending (claimable now) and stamps <c>ReceptorRequeuedAt</c>, only if the hook is
    /// still Failed/<c>RECEIVER_CUIT_MISSING</c> and was never re-queued. Returns false when another
    /// request already handled it (idempotent).
    /// </summary>
    Task<bool> TryRequeueAsync(Guid hookId, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps the hook Failed, switches its code to <paramref name="manualReviewCode"/> and stamps
    /// <c>ReceptorRequeuedAt</c> (same once-only guard as <see cref="TryRequeueAsync"/>).
    /// </summary>
    Task<bool> TryFlagManualReviewAsync(
        Guid hookId,
        string manualReviewCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}

/// <summary>Saved receptor profile plus the ticket fiscal data used only for the first-render prefill.</summary>
public sealed record ReceptorProfileSnapshot(
    string? ConditionKey,
    int? CondicionIvaId,
    int? DocTipo,
    string? DocNro,
    string? Name,
    int Version,
    string? TicketCuit,
    string? TicketIvaCondition,
    string? TicketLegalName);

public sealed record ReceptorProfileWrite(
    string ConditionKey,
    int CondicionIvaId,
    int DocTipo,
    string DocNro,
    string Name);

public sealed record ReceptorRequeueCandidate(Guid HookId, DateTime CreatedAtUtc);
