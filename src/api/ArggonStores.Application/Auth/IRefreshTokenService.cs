using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Auth;

public record IssuedRefreshToken(string RawToken, RefreshToken Token);

public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint);
    Task<IssuedRefreshToken?> ValidateAndRotateAsync(string rawToken, string? deviceFingerprint);
    Task RevokeAsync(string rawToken);
}
