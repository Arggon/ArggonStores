using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IRefreshTokenRepository : IRepository<RefreshToken>
{
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default);
    Task RevokeAllForStoreUsersAsync(Guid storeId, CancellationToken ct = default);
    Task RevokeAllForCustomerAsync(Guid customerId, CancellationToken ct = default);

    Task<List<RefreshToken>> GetByCustomerAsync(Guid customerId, CancellationToken ct = default);

    Task ForgetDeviceFingerprintsForCustomerAsync(Guid customerId, CancellationToken ct = default);

    Task RevokeAllForCustomerExceptFamilyAsync(Guid customerId, string keepTokenHash, CancellationToken ct = default);
    Task<int> PruneExpiredAsync(CancellationToken ct = default);
}
