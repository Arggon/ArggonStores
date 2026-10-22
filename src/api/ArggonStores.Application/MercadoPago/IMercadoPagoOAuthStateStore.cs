namespace ArggonStores.Application.MercadoPago;

/// <summary>
/// Issues and consumes the OAuth <c>state</c> for the MercadoPago seller link flow
/// (Security #724). A state is random, bound to the initiating Manager and store,
/// expires after <see cref="Lifetime"/>, and can be consumed only once.
/// </summary>
public interface IMercadoPagoOAuthStateStore
{
    static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>Creates a new state for <paramref name="storeId"/> initiated by <paramref name="userId"/>.</summary>
    Task<string> IssueAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically consumes <paramref name="state"/>. Returns <see langword="null"/> when the
    /// state is unknown (tampered/forged), already used (replayed), expired, or its
    /// initiating user is no longer an active Manager of the store.
    /// </summary>
    Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, CancellationToken cancellationToken = default);
}

public sealed record MercadoPagoOAuthStateGrant(Guid StoreId, Guid UserId);
