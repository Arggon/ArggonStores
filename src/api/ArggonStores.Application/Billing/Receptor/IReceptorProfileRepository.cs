namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// Persistence port for the receptor billing profile (columns on <c>Stores</c>) and the
/// NeedsReceptor promotion of <c>SubscriptionInvoiceHooks</c>. Implemented in Infrastructure; every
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

    /// <summary>True when ≥1 hook of the store is <c>NeedsReceptor</c> (not yet issued).</summary>
    Task<bool> HasPendingReceptorFailureAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>NeedsReceptor hooks for this store (promotable or already flagged for review).</summary>
    Task<IReadOnlyList<ReceptorRequeueCandidate>> ListRequeueCandidatesAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Compare-and-swap: NeedsReceptor → Pending, only when <paramref name="storeId"/> matches,
    /// the status is still NeedsReceptor, and the hook's ART CreatedAt is inside the services
    /// CbteFch window. Requires exactly one row affected. Wrong-store / terminal / already
    /// promoted / outside-window updates match nothing.
    /// </summary>
    Task<bool> TryPromoteAsync(
        Guid storeId,
        Guid hookId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Compare-and-swap: stays NeedsReceptor, stamps the manual-review code and
    /// <c>ReceptorRequeuedAt</c>, only when <paramref name="storeId"/> matches and the status is
    /// still NeedsReceptor. Requires exactly one row affected.
    /// </summary>
    Task<bool> TryFlagManualReviewAsync(
        Guid storeId,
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
