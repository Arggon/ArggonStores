using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Auth;

public record IssuedRefreshToken(string RawToken, RefreshToken Token);

public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint, CancellationToken cancellationToken = default);
    Task<IssuedRefreshToken?> ValidateAndRotateAsync(string rawToken, string? deviceFingerprint, CancellationToken cancellationToken = default);
    Task RevokeAsync(string rawToken, CancellationToken cancellationToken = default);
}
