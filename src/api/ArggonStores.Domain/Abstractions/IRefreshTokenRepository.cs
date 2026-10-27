using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IRefreshTokenRepository : IRepository<RefreshToken>
{
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default);
    /// <summary>Revokes every active refresh token of the staff users of a store (#928).</summary>
    Task RevokeAllForStoreUsersAsync(Guid storeId, CancellationToken ct = default);
    Task RevokeAllForCustomerAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>
    /// Revokes every active refresh token of the customer except the family the given
    /// (already-hashed) token belongs to — used by the password change so the session
    /// that performed the change survives while other devices are signed out.
    /// </summary>
    Task RevokeAllForCustomerExceptFamilyAsync(Guid customerId, string keepTokenHash, CancellationToken ct = default);
    Task<int> PruneExpiredAsync(CancellationToken ct = default);
}
