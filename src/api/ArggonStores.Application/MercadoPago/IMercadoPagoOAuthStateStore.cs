namespace ArggonStores.Application.MercadoPago;

/// <summary>
/// Issues and consumes the OAuth <c>state</c> for the MercadoPago seller link flow
/// (Security #724). A state is random, bound to the initiating Manager, store and
/// browser (through a nonce cookie), expires after <see cref="Lifetime"/>, and can be
/// consumed only once.
/// </summary>
public interface IMercadoPagoOAuthStateStore
{
    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Creates a new state for <paramref name="storeId"/> initiated by <paramref name="userId"/>,
    /// plus a browser nonce the caller must set as a cookie. Only hashes are stored. Any
    /// earlier unconsumed state of the same Manager and store is revoked, so a Manager has
    /// at most one flow in flight per store.
    /// </summary>
    Task<MercadoPagoOAuthStateIssue> IssueAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically consumes <paramref name="state"/> (it is burned even when the nonce does not
    /// match). Returns <see langword="null"/> when the state is unknown (tampered/forged),
    /// already used (replayed), expired, when <paramref name="browserNonce"/> is missing or
    /// does not match the one issued with it, or when the initiating user is no longer an
    /// active Manager of the store.
    /// </summary>
    Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, string? browserNonce, CancellationToken cancellationToken = default);

    /// <summary>Deletes expired and consumed rows. Returns the number of rows removed.</summary>
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}

public sealed record MercadoPagoOAuthStateIssue(string State, string BrowserNonce);

public sealed record MercadoPagoOAuthStateGrant(Guid StoreId, Guid UserId);
