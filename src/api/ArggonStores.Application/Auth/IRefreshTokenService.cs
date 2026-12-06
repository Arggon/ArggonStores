using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Auth;

public record IssuedRefreshToken(string RawToken, RefreshToken Token);

public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint, CancellationToken cancellationToken = default);

    Task<IssuedRefreshToken> IssueCustomerRefreshTokenAsync(Guid customerId, string? deviceFingerprint, CancellationToken cancellationToken = default);

    Task<IssuedRefreshToken?> ValidateAndRotateAsync(string rawToken, string? deviceFingerprint, CancellationToken cancellationToken = default);

    Task RevokeAsync(string rawToken, CancellationToken cancellationToken = default);

    Task RevokeFamilyAsync(string rawToken, CancellationToken cancellationToken = default);

    Task RevokeAllForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task RevokeAllForCustomerExceptFamilyAsync(Guid customerId, string rawKeepToken, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefreshToken>> GetSessionsForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task ForgetCustomerSessionsAsync(Guid customerId, CancellationToken cancellationToken = default);
}
