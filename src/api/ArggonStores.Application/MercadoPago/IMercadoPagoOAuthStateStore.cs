namespace ArggonStores.Application.MercadoPago;

/// <summary>
/// One-time tickets and OAuth <c>state</c> for the MercadoPago seller link flow
/// (Security #724). The POS and the API are different sites in production, so the
/// browser-binding nonce cookie cannot be set from a cross-site fetch. Instead:
/// the authenticated authorize call issues a short-lived <b>ticket</b>; the browser
/// navigates top-level to the API's start endpoint, which redeems the ticket once,
/// creates the state plus browser nonce, and sets the nonce cookie first-party.
/// </summary>
public interface IMercadoPagoOAuthStateStore
{
    /// <summary>How long a ticket can be redeemed at the start endpoint.</summary>
    static readonly TimeSpan TicketLifetime = TimeSpan.FromSeconds(60);

    /// <summary>How long the state (and nonce cookie) live after the ticket is redeemed.</summary>
    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>Tickets a Manager can issue per store within <see cref="IssueWindow"/> (Security P3).</summary>
    const int MaxIssuesPerWindow = 10;

    static readonly TimeSpan IssueWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Creates a one-time ticket for <paramref name="storeId"/> initiated by <paramref name="userId"/>.
    /// Only its hash is stored. Any earlier pending flow of the same Manager and store is revoked.
    /// Returns <see langword="null"/> when the Manager exceeded <see cref="MaxIssuesPerWindow"/>
    /// for that store (rate limit per user and store, shared across API replicas).
    /// </summary>
    Task<string?> IssueTicketAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically redeems <paramref name="ticket"/> for <paramref name="storeId"/> (single use, one
    /// conditional UPDATE) and creates the state and browser nonce. Returns <see langword="null"/>
    /// when the ticket is unknown, expired, already redeemed, issued for another store, or when the
    /// initiating user is no longer an active Manager of that store.
    /// </summary>
    Task<MercadoPagoOAuthStateIssue?> StartAsync(Guid storeId, string? ticket, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically consumes <paramref name="state"/> (it is burned even when the nonce does not
    /// match). Returns <see langword="null"/> when the state is unknown (tampered/forged),
    /// already used (replayed), expired, when <paramref name="browserNonce"/> is missing or
    /// does not match the one issued with it, or when the initiating user is no longer an
    /// active Manager of the store.
    /// </summary>
    /// <remarks>
    /// <paramref name="browserNonceForStore"/> receives the store the state was issued for and
    /// returns the nonce cookie value the browser sent for that store. Cookies are named per store,
    /// so two flows in one browser (two stores, or two tabs) never overwrite each other's nonce.
    /// </remarks>
    Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, Func<Guid, string?> browserNonceForStore, CancellationToken cancellationToken = default);

    /// <summary>Deletes expired and consumed rows. Returns the number of rows removed.</summary>
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}

public sealed record MercadoPagoOAuthStateIssue(Guid StoreId, Guid UserId, string State, string BrowserNonce);

public sealed record MercadoPagoOAuthStateGrant(Guid StoreId, Guid UserId);
