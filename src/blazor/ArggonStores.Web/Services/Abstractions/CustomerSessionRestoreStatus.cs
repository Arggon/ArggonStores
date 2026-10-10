namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Outcome of the customer session bootstrap (see
/// <see cref="ICustomerSessionState.InitializeAsync"/>).
/// </summary>
public enum CustomerSessionRestoreStatus
{
    /// <summary>No bootstrap has run yet.</summary>
    NotAttempted,

    /// <summary>There is no session to restore (no hint cookie, or the refresh was rejected).</summary>
    Guest,

    /// <summary>A session was restored from the refresh cookie.</summary>
    Authenticated,

    /// <summary>
    /// The bootstrap could not complete for a transient reason (rate limit exhausted,
    /// API unreachable). The visitor is not necessarily a guest — a retry
    /// (<see cref="ICustomerSessionState.RetryRestoreAsync"/>) may restore the session.
    /// </summary>
    Failed,
}
